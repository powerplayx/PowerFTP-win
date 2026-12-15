using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PowerFTP
{
    /// <summary>
    /// Synchronous FTP/FTPS operations built on FtpWebRequest. Methods are safe to
    /// call from multiple worker threads; file transfers are limited to two at once
    /// and cancellation aborts the active requests.
    /// </summary>
    public sealed class FtpClientService : IDisposable
    {
        private const int ResponseTimeoutMs = 30000;
        private const int StreamTimeoutMs = 60000;
        private const int BufferSize = 65536;
        private const int MaxTreeDepth = 64;
        private const int MaxConcurrentFileTransfers = 2;

        private static readonly ConcurrentDictionary<string, int> TrustedHostCounts =
            new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private readonly SiteProfile _site;
        private readonly ConcurrentDictionary<string, byte> _knownDirectories =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private readonly string _connectionGroup;
        private readonly SemaphoreSlim _transferSlots = new SemaphoreSlim(MaxConcurrentFileTransfers, MaxConcurrentFileTransfers);
        private bool _trustRegistered;
        private bool _disposed;
        private volatile bool _mlsdUnavailable;

        private sealed class FolderTransferItem
        {
            public string LocalPath;
            public string RemotePath;
            public string Name;
        }

        static FtpClientService()
        {
            ServicePointManager.ServerCertificateValidationCallback = ValidateCertificate;
        }

        public FtpClientService(SiteProfile site)
        {
            if (site == null) throw new ArgumentNullException("site");
            _site = site.Clone();
            _site.Host = (string.IsNullOrWhiteSpace(_site.Host) ? "" : _site.Host.Trim());
            _connectionGroup = "PowerFTP-" + Guid.NewGuid().ToString("N");
            _knownDirectories["/"] = 1;

            if (_site.TrustInvalidCertificate && _site.Host.Length > 0)
            {
                string key = HostTrustKey(_site.Host);
                TrustedHostCounts.AddOrUpdate(key, 1, delegate(string k, int v) { return v + 1; });
                _trustRegistered = true;
            }
        }

        public SiteProfile Site
        {
            get { return _site.Clone(); }
        }

        public List<FileEntry> Connect(CancellationToken ct)
        {
            string startPath = NormalizeRemoteDirectory(_site.RemotePath);
            List<FileEntry> entries = ListDirectory(startPath, ct);
            _knownDirectories[startPath] = 1;
            return entries;
        }

        public List<FileEntry> ListDirectory(string remoteDirectory, CancellationToken ct)
        {
            return ListDirectory(remoteDirectory, false, ct);
        }

        public List<FileEntry> ListDirectory(string remoteDirectory, bool includeHidden, CancellationToken ct)
        {
            if (!includeHidden) return ListDirectoryCore(remoteDirectory, false, ct);

            // Always merge the normal listing. A server can accept LIST -a but return
            // an empty or partial result, and the visible entries must never vanish
            // just because hidden entries were requested.
            List<FileEntry> listEntries = null;
            Exception listError = null;
            try
            {
                listEntries = ListDirectoryCore(remoteDirectory, false, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                listError = ex;
            }

            List<FileEntry> hiddenEntries = null;
            try
            {
                hiddenEntries = ListDirectoryCore(remoteDirectory, true, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                hiddenEntries = null;
            }

            List<FileEntry> mlsdEntries;
            bool mlsdSucceeded = TryListDirectoryMlsd(remoteDirectory, ct, out mlsdEntries);

            List<FileEntry> merged = new List<FileEntry>();
            if (listEntries != null) merged = MergeDirectoryEntries(merged, listEntries);
            if (hiddenEntries != null) merged = MergeDirectoryEntries(merged, hiddenEntries);
            if (mlsdSucceeded) merged = MergeDirectoryEntries(merged, mlsdEntries);

            if (listEntries == null && hiddenEntries == null && !mlsdSucceeded)
            {
                if (listError != null) throw listError;
                throw new IOException("The server returned no directory listing data.");
            }
            return merged;
        }

        private List<FileEntry> ListDirectoryCore(string remoteDirectory, bool includeHidden, CancellationToken ct)
        {
            string normalized = NormalizeRemoteDirectory(remoteDirectory);
            try
            {
                FtpWebRequest request = CreateListingRequest(normalized, includeHidden);
                using (ct.Register(delegate { AbortQuietly(request); }))
                {
                    string text;
                    using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                    {
                        using (Stream stream = response.GetResponseStream())
                        {
                            if (stream == null) throw new IOException("The server returned no directory listing data.");
                            using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false), true, 4096, true))
                            {
                                text = reader.ReadToEnd();
                            }
                        }
                    }

                    ct.ThrowIfCancellationRequested();
                    List<FileEntry> entries = ListingParser.Parse(text);
                    _knownDirectories[normalized] = 1;
                    foreach (FileEntry entry in entries)
                    {
                        if (entry.IsDirectory && IsValidRemoteName(entry.Name))
                        {
                            _knownDirectories[CombineRemoteDirectory(normalized, entry.Name)] = 1;
                        }
                    }
                    return entries;
                }
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        private bool TryListDirectoryMlsd(string remoteDirectory, CancellationToken ct, out List<FileEntry> entries)
        {
            entries = null;
            if (_mlsdUnavailable) return false;
            try
            {
                string normalized = NormalizeRemoteDirectory(remoteDirectory);
                FtpWebRequest request = CreateListingRequest(normalized, false);
                if (!TryUseMlsdMethod(request)) return false;
                using (ct.Register(delegate { AbortQuietly(request); }))
                {
                    string text;
                    using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                    {
                        using (Stream stream = response.GetResponseStream())
                        {
                            if (stream == null) return false;
                            using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false), true, 4096, true))
                            {
                                text = reader.ReadToEnd();
                            }
                        }
                    }

                    ct.ThrowIfCancellationRequested();
                    entries = ListingParser.ParseMlsd(text);
                    return true;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (WebException web)
            {
                FtpWebResponse response = web.Response as FtpWebResponse;
                if (response != null)
                {
                    FtpStatusCode status = FtpStatusCode.Undefined;
                    try { status = response.StatusCode; } catch { }
                    if (status == FtpStatusCode.CommandSyntaxError ||
                        status == FtpStatusCode.ArgumentSyntaxError ||
                        status == FtpStatusCode.CommandNotImplemented)
                    {
                        _mlsdUnavailable = true;
                    }
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool TryUseMlsdMethod(FtpWebRequest request)
        {
            // FtpWebRequest validates Method against a fixed set that predates MLSD,
            // but the wire behavior of MLSD is the same as LIST. Replace the cached
            // method metadata as a guarded fallback so servers that hide dot files
            // from LIST (but return them for MLSD) are supported. Any reflection
            // failure simply leaves the caller on the LIST path.
            try
            {
                BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                FieldInfo requestMethodField = typeof(FtpWebRequest).GetField("m_MethodInfo", instanceFlags);
                if (requestMethodField == null) return false;
                object listMethodInfo = requestMethodField.GetValue(request);
                if (listMethodInfo == null) return false;

                Type methodInfoType = listMethodInfo.GetType();
                FieldInfo operationField = methodInfoType.GetField("Operation", instanceFlags);
                FieldInfo methodFlagsField = methodInfoType.GetField("Flags", instanceFlags);
                FieldInfo httpCommandField = methodInfoType.GetField("HttpCommand", instanceFlags);
                if (operationField == null || methodFlagsField == null || httpCommandField == null) return false;

                ConstructorInfo constructor = null;
                ConstructorInfo[] constructors = methodInfoType.GetConstructors(instanceFlags);
                for (int i = 0; i < constructors.Length; i++)
                {
                    if (constructors[i].GetParameters().Length == 4)
                    {
                        constructor = constructors[i];
                        break;
                    }
                }
                if (constructor == null) return false;

                object mlsdMethodInfo = constructor.Invoke(new object[]
                {
                    "MLSD",
                    operationField.GetValue(listMethodInfo),
                    methodFlagsField.GetValue(listMethodInfo),
                    httpCommandField.GetValue(listMethodInfo)
                });
                requestMethodField.SetValue(request, mlsdMethodInfo);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<FileEntry> MergeDirectoryEntries(List<FileEntry> primary, List<FileEntry> secondary)
        {
            List<FileEntry> result = new List<FileEntry>();
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            if (primary != null)
            {
                for (int i = 0; i < primary.Count; i++)
                {
                    FileEntry entry = primary[i];
                    if (entry != null && names.Add(entry.Name)) result.Add(entry);
                }
            }
            if (secondary != null)
            {
                for (int i = 0; i < secondary.Count; i++)
                {
                    FileEntry entry = secondary[i];
                    if (entry != null && names.Add(entry.Name)) result.Add(entry);
                }
            }
            return result;
        }

        public void UploadFile(string localPath, string remoteFilePath, Action<long> progress, CancellationToken ct)
        {
            FileInfo info = new FileInfo(localPath);
            if (!info.Exists) throw new FileNotFoundException("The local file was not found: " + localPath, localPath);

            try
            {
                _transferSlots.Wait(ct);
                try
                {
                    string normalizedRemote = NormalizeRemoteFile(remoteFilePath);
                    FtpWebRequest request = CreateRequest(normalizedRemote, WebRequestMethods.Ftp.UploadFile, false, ct);
                    request.ContentLength = info.Length;

                    using (ct.Register(delegate { AbortQuietly(request); }))
                    {
                        using (FileStream source = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan))
                        {
                            using (Stream target = request.GetRequestStream())
                            {
                                CopyStream(source, target, info.Length, progress, ct);
                            }
                        }

                        ct.ThrowIfCancellationRequested();
                        using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                        {
                            // Reading the response completes the data connection handshake.
                        }
                    }
                }
                finally
                {
                    _transferSlots.Release();
                }
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public void DownloadFile(string remoteFilePath, string localPath, Action<long> progress, CancellationToken ct)
        {
            string tempPath = localPath + ".powerftp-" + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                _transferSlots.Wait(ct);
                try
                {
                    string normalizedRemote = NormalizeRemoteFile(remoteFilePath);
                    string parent = Path.GetDirectoryName(localPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    FtpWebRequest request = CreateRequest(normalizedRemote, WebRequestMethods.Ftp.DownloadFile, false, ct);
                    using (ct.Register(delegate { AbortQuietly(request); }))
                    {
                        using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                        {
                            using (Stream source = response.GetResponseStream())
                            {
                                if (source == null) throw new IOException("The server returned no download data.");
                                using (FileStream target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.SequentialScan))
                                {
                                    long length = -1;
                                    try { length = response.ContentLength; } catch { length = -1; }
                                    CopyStream(source, target, length, progress, ct);
                                }
                            }
                        }

                        ct.ThrowIfCancellationRequested();
                        if (Directory.Exists(localPath)) throw new IOException("A local folder with the same name already exists: " + localPath);
                        if (File.Exists(localPath)) File.Delete(localPath);
                        File.Move(tempPath, localPath);
                    }
                }
                finally
                {
                    _transferSlots.Release();
                }
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempPath);
                throw Translate(ex, ct);
            }
        }

        public void MakeDirectory(string remoteDirectory, CancellationToken ct)
        {
            string normalized = NormalizeRemoteDirectory(remoteDirectory);
            try
            {
                FtpWebRequest request = CreateRequest(normalized, WebRequestMethods.Ftp.MakeDirectory, true, ct);
                using (ct.Register(delegate { AbortQuietly(request); }))
                {
                    using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                    {
                    }
                }
                _knownDirectories[normalized] = 1;
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public void EnsureRemoteDirectory(string remoteDirectory, CancellationToken ct)
        {
            string normalized = NormalizeRemoteDirectory(remoteDirectory);
            if (_knownDirectories.ContainsKey(normalized)) return;

            string current = "/";
            string trimmed = normalized.Trim('/');
            if (trimmed.Length > 0)
            {
                string[] segments = trimmed.Split('/');
                foreach (string segment in segments)
                {
                    if (segment.Length == 0) continue;
                    current = current + segment + "/";
                    if (_knownDirectories.ContainsKey(current)) continue;
                    try
                    {
                        MakeDirectory(current, ct);
                    }
                    catch (FtpClientException)
                    {
                        // The directory may already exist on the server. Verify by listing it.
                        ListDirectory(current, ct);
                    }
                }
            }

            if (!_knownDirectories.ContainsKey(normalized))
            {
                ListDirectory(normalized, ct);
            }
        }

        public void DeleteFile(string remoteFilePath, CancellationToken ct)
        {
            try
            {
                FtpWebRequest request = CreateRequest(NormalizeRemoteFile(remoteFilePath), WebRequestMethods.Ftp.DeleteFile, false, ct);
                using (ct.Register(delegate { AbortQuietly(request); }))
                {
                    using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public void RemoveDirectory(string remoteDirectory, CancellationToken ct)
        {
            string normalized = NormalizeRemoteDirectory(remoteDirectory);
            try
            {
                FtpWebRequest request = CreateRequest(normalized, WebRequestMethods.Ftp.RemoveDirectory, true, ct);
                using (ct.Register(delegate { AbortQuietly(request); }))
                {
                    using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                    {
                    }
                }
                byte ignored;
                _knownDirectories.TryRemove(normalized, out ignored);
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public void Rename(string remoteDirectory, string oldName, string newName, CancellationToken ct)
        {
            if (!IsValidRemoteName(oldName)) throw new ArgumentException("The current name is not a valid file name.");
            if (!IsValidRemoteName(newName)) throw new ArgumentException("The new name is not a valid file name.");
            try
            {
                FtpWebRequest request = CreateRequest(CombineRemotePath(remoteDirectory, oldName), WebRequestMethods.Ftp.Rename, false, ct);
                request.RenameTo = CombineRemotePath(remoteDirectory, newName);
                using (ct.Register(delegate { AbortQuietly(request); }))
                {
                    using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public void UploadDirectory(string localDirectory, string remoteDirectory, Action<long> bytes, Action<string> currentItem, CancellationToken ct)
        {
            UploadDirectory(localDirectory, remoteDirectory, bytes, currentItem, null, ct);
        }

        public void UploadDirectory(string localDirectory, string remoteDirectory, Action<long> bytes, Action<string> currentItem, Action<int, int> fileProgress, CancellationToken ct)
        {
            DirectoryInfo info = new DirectoryInfo(localDirectory);
            if (!info.Exists) throw new DirectoryNotFoundException("The local folder was not found: " + localDirectory);
            try
            {
                List<FolderTransferItem> files = new List<FolderTransferItem>();
                UploadFolderRecursive(info, NormalizeRemoteDirectory(remoteDirectory), ct, 0, files);
                int total = files.Count;
                if (fileProgress != null) fileProgress(0, total);
                int finished = 0;
                Parallel.ForEach(files,
                    new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentFileTransfers, CancellationToken = ct },
                    delegate(FolderTransferItem item)
                    {
                        if (currentItem != null) currentItem(item.Name);
                        UploadFile(item.LocalPath, item.RemotePath, bytes, ct);
                        int done = Interlocked.Increment(ref finished);
                        if (fileProgress != null) fileProgress(done, total);
                    });
            }
            catch (AggregateException ex)
            {
                throw Translate(UnwrapAggregateException(ex), ct);
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public void DownloadDirectory(string remoteDirectory, string localDirectory, Action<long> bytes, Action<string> currentItem, CancellationToken ct)
        {
            DownloadDirectory(remoteDirectory, localDirectory, bytes, currentItem, null, ct);
        }

        public void DownloadDirectory(string remoteDirectory, string localDirectory, Action<long> bytes, Action<string> currentItem, Action<int, int> fileProgress, CancellationToken ct)
        {
            try
            {
                List<FolderTransferItem> files = new List<FolderTransferItem>();
                DownloadFolderRecursive(NormalizeRemoteDirectory(remoteDirectory), localDirectory, ct, 0, files);
                int total = files.Count;
                if (fileProgress != null) fileProgress(0, total);
                int finished = 0;
                Parallel.ForEach(files,
                    new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentFileTransfers, CancellationToken = ct },
                    delegate(FolderTransferItem item)
                    {
                        if (currentItem != null) currentItem(item.Name);
                        DownloadFile(item.RemotePath, item.LocalPath, bytes, ct);
                        int done = Interlocked.Increment(ref finished);
                        if (fileProgress != null) fileProgress(done, total);
                    });
            }
            catch (AggregateException ex)
            {
                throw Translate(UnwrapAggregateException(ex), ct);
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
        }

        public List<string> DeleteRemoteDirectoryRecursive(string remoteDirectory, Action<string> currentItem, CancellationToken ct)
        {
            List<string> failures = new List<string>();
            try
            {
                DeleteRemoteFolderRecursive(NormalizeRemoteDirectory(remoteDirectory), currentItem, ct, 0, failures);
            }
            catch (Exception ex)
            {
                throw Translate(ex, ct);
            }
            return failures;
        }

        private void UploadFolderRecursive(DirectoryInfo directory, string remoteDirectory, CancellationToken ct, int depth, List<FolderTransferItem> items)
        {
            ct.ThrowIfCancellationRequested();
            if (depth > MaxTreeDepth) throw new IOException("The local folder tree is too deep to upload safely.");
            EnsureRemoteDirectory(remoteDirectory, ct);

            FileInfo[] files;
            DirectoryInfo[] subdirectories;
            try
            {
                files = directory.GetFiles();
                subdirectories = directory.GetDirectories();
            }
            catch (Exception ex)
            {
                throw new IOException("Cannot read local folder " + directory.FullName + ": " + ex.Message, ex);
            }

            Array.Sort(files, delegate(FileInfo a, FileInfo b) { return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name); });
            Array.Sort(subdirectories, delegate(DirectoryInfo a, DirectoryInfo b) { return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name); });

            foreach (FileInfo file in files)
            {
                ct.ThrowIfCancellationRequested();
                FolderTransferItem item = new FolderTransferItem();
                item.LocalPath = file.FullName;
                item.RemotePath = CombineRemotePath(remoteDirectory, file.Name);
                item.Name = file.Name;
                items.Add(item);
            }

            foreach (DirectoryInfo subdirectory in subdirectories)
            {
                ct.ThrowIfCancellationRequested();
                if ((subdirectory.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (IsValidRemoteName(subdirectory.Name))
                {
                    UploadFolderRecursive(subdirectory, CombineRemoteDirectory(remoteDirectory, subdirectory.Name), ct, depth + 1, items);
                }
            }
        }

        private void DownloadFolderRecursive(string remoteDirectory, string localDirectory, CancellationToken ct, int depth, List<FolderTransferItem> files)
        {
            ct.ThrowIfCancellationRequested();
            if (depth > MaxTreeDepth) throw new IOException("The remote folder tree is too deep to download safely.");
            Directory.CreateDirectory(localDirectory);
            List<FileEntry> entries = ListDirectory(remoteDirectory, ct);
            entries.Sort(delegate(FileEntry a, FileEntry b)
            {
                if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            });

            foreach (FileEntry entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsValidRemoteName(entry.Name)) continue;
                string safeName = SanitizeLocalFileName(entry.Name);
                string localPath = Path.Combine(localDirectory, safeName);
                if (entry.IsDirectory)
                {
                    DownloadFolderRecursive(CombineRemoteDirectory(remoteDirectory, entry.Name), localPath, ct, depth + 1, files);
                }
                else
                {
                    FolderTransferItem item = new FolderTransferItem();
                    item.LocalPath = localPath;
                    item.RemotePath = CombineRemotePath(remoteDirectory, entry.Name);
                    item.Name = entry.Name;
                    files.Add(item);
                }
            }
        }

        private bool DeleteRemoteFolderRecursive(
            string remoteDirectory, Action<string> currentItem, CancellationToken ct, int depth, List<string> failures)
        {
            ct.ThrowIfCancellationRequested();
            if (depth > MaxTreeDepth)
            {
                failures.Add(remoteDirectory + "  -  The remote folder tree is too deep to delete safely.");
                return false;
            }

            List<FileEntry> entries;
            try
            {
                entries = ListDirectory(remoteDirectory, true, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures.Add(remoteDirectory + "  -  " + DescribeException(ex));
                return false;
            }

            bool contentsDeleted = true;
            foreach (FileEntry entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsValidRemoteName(entry.Name))
                {
                    failures.Add(remoteDirectory + "  -  The server returned an entry with an invalid name: " + entry.Name);
                    contentsDeleted = false;
                    continue;
                }

                string entryPath = entry.IsDirectory
                    ? CombineRemoteDirectory(remoteDirectory, entry.Name)
                    : CombineRemotePath(remoteDirectory, entry.Name);
                try
                {
                    if (entry.IsDirectory)
                    {
                        if (!DeleteRemoteFolderRecursive(entryPath, currentItem, ct, depth + 1, failures))
                        {
                            contentsDeleted = false;
                        }
                    }
                    else
                    {
                        if (currentItem != null) currentItem(entry.Name);
                        DeleteFile(entryPath, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failures.Add(entryPath + "  -  " + DescribeException(ex));
                    contentsDeleted = false;
                }
            }

            if (!contentsDeleted) return false;
            try
            {
                RemoveDirectory(remoteDirectory, ct);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures.Add(remoteDirectory + "  -  " + DescribeException(ex));
                return false;
            }
        }

        private FtpWebRequest CreateRequest(string remotePath, string method, bool directory, CancellationToken ct)
        {
            Uri uri = BuildUri(remotePath, directory);
            return CreateRequest(uri, method);
        }

        private FtpWebRequest CreateListingRequest(string normalizedRemoteDirectory, bool includeHidden)
        {
            Uri uri = BuildUri(normalizedRemoteDirectory, true);
            if (includeHidden)
            {
                // FtpWebRequest puts a space between the command and the path.
                // The old " -a" suffix produced "LIST  -a"; vsftpd treats the
                // leading space as a filename filter and returns an empty list.
                // Appending "-a" to the directory URI produces "LIST -a".
                uri = new Uri(uri.AbsoluteUri + "-a", UriKind.Absolute);
            }
            return CreateRequest(uri, WebRequestMethods.Ftp.ListDirectoryDetails);
        }

        private FtpWebRequest CreateRequest(Uri uri, string method)
        {
            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(uri);
            request.Method = method;
            request.Credentials = BuildCredentials();
            request.UsePassive = _site.PassiveMode;
            request.UseBinary = true;
            request.KeepAlive = true;
            request.EnableSsl = _site.UseTls;
            request.Timeout = ResponseTimeoutMs;
            request.ReadWriteTimeout = StreamTimeoutMs;
            request.ConnectionGroupName = _connectionGroup;
            return request;
        }

        private NetworkCredential BuildCredentials()
        {
            string user = string.IsNullOrWhiteSpace(_site.Username) ? "anonymous" : _site.Username.Trim();
            string password;
            if (string.IsNullOrWhiteSpace(_site.Username))
            {
                password = string.IsNullOrEmpty(_site.Password) ? "anonymous@" : _site.Password;
            }
            else
            {
                password = _site.Password ?? "";
            }
            return new NetworkCredential(user, password);
        }

        private Uri BuildUri(string remotePath, bool directory)
        {
            string normalized = directory ? NormalizeRemoteDirectory(remotePath) : NormalizeRemoteFile(remotePath);
            string host = PrepareHost(_site.Host);
            int port = _site.Port > 0 && _site.Port <= 65535 ? _site.Port : 21;
            string authority = "ftp://" + host + ":" + port.ToString(CultureInfo.InvariantCulture);
            return new Uri(authority + EscapeRemotePath(normalized), UriKind.Absolute);
        }

        private static string PrepareHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("A server host name is required.");
            string value = host.Trim();
            if (value.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(6);
            if (value.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(7);
            value = value.TrimEnd('/');
            if (value.Length == 0 || value.IndexOf('/') >= 0 || value.IndexOf(' ') >= 0 || value.IndexOf('\t') >= 0)
            {
                throw new ArgumentException("The server host name is not valid. Enter a host name or IP address only.");
            }
            if (!value.StartsWith("[", StringComparison.Ordinal) && value.IndexOf(':') >= 0)
            {
                value = "[" + value + "]";
            }
            return value;
        }

        private static string HostTrustKey(string host)
        {
            string value = host.Trim().ToLowerInvariant();
            if (value.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(6);
            if (value.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(7);
            return value.TrimEnd('/');
        }

        private static void AbortQuietly(FtpWebRequest request)
        {
            try { request.Abort(); } catch { }
        }

        private Exception Translate(Exception ex, CancellationToken ct)
        {
            if (ct.IsCancellationRequested) return new OperationCanceledException("The operation was canceled.", ct);
            if (ex is OperationCanceledException) return ex;
            if (ex is FtpClientException) return ex;
            WebException web = ex as WebException;
            if (web != null) return new FtpClientException(DescribeWebException(web), web);
            return ex;
        }

        private static Exception UnwrapAggregateException(AggregateException ex)
        {
            AggregateException flat = ex.Flatten();
            if (flat.InnerExceptions.Count > 0) return flat.InnerExceptions[0];
            return ex;
        }

        public static string DescribeException(Exception ex)
        {
            if (ex == null) return "Unknown error.";
            FtpClientException ftp = ex as FtpClientException;
            if (ftp != null) return ftp.Message;
            WebException web = ex as WebException;
            if (web != null) return DescribeWebException(web);
            if (ex is OperationCanceledException) return "The operation was canceled.";
            return string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
        }

        public static string DescribeWebException(WebException web)
        {
            if (web == null) return "The server request failed.";
            FtpWebResponse response = web.Response as FtpWebResponse;
            if (response != null)
            {
                string description = "";
                try { description = response.StatusDescription; } catch { }
                string code = "";
                try { code = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture); } catch { }
                if (string.IsNullOrWhiteSpace(description)) description = response.StatusCode.ToString();
                else description = description.Trim();
                if (code.Length > 0 && !description.StartsWith(code, StringComparison.Ordinal)) description = code + " " + description;
                return "The server replied: " + description;
            }

            switch (web.Status)
            {
                case WebExceptionStatus.Timeout:
                    return "The server did not respond in time. Check the host, port, and passive-mode setting.";
                case WebExceptionStatus.NameResolutionFailure:
                    return "The server host name could not be found. Check the host name.";
                case WebExceptionStatus.ConnectFailure:
                    return "Could not connect to the server. Check the host, port, firewall, and passive-mode setting.";
                case WebExceptionStatus.TrustFailure:
                    return "TLS certificate validation failed. Enable \"Trust invalid TLS certificate\" only for servers you trust.";
                case WebExceptionStatus.SecureChannelFailure:
                    return "Could not establish a secure TLS connection. Check that the server supports explicit FTPS on this port.";
                case WebExceptionStatus.ProtocolError:
                    return "The FTP protocol handshake failed.";
            }

            if (web.InnerException != null && !string.IsNullOrEmpty(web.InnerException.Message))
            {
                return web.Message + " (" + web.InnerException.Message + ")";
            }
            return web.Message;
        }

        private static bool ValidateCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors)
        {
            if (errors == SslPolicyErrors.None) return true;
            if (certificate == null) return false;
            FtpWebRequest request = sender as FtpWebRequest;
            if (request != null && request.RequestUri != null)
            {
                string host = HostTrustKey(request.RequestUri.Host);
                int count;
                return TrustedHostCounts.TryGetValue(host, out count) && count > 0;
            }

            // Some runtime builds pass the SslStream rather than the request as the sender.
            // Trust decisions are only active for hosts whose profile opted in, and the UI
            // keeps a single connection active at a time.
            return TrustedHostCounts.Count > 0;
        }

        private static void CopyStream(Stream source, Stream target, long totalHint, Action<long> progress, CancellationToken ct)
        {
            byte[] buffer = new byte[BufferSize];
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int read = source.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                target.Write(buffer, 0, read);
                if (progress != null) progress(read);
            }
            target.Flush();
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        public static string NormalizeRemoteDirectory(string path)
        {
            return NormalizePath(path, true);
        }

        public static string NormalizeRemoteFile(string path)
        {
            return NormalizePath(path, false);
        }

        private static string NormalizePath(string path, bool directory)
        {
            if (string.IsNullOrWhiteSpace(path)) return "/";
            string value = path.Trim().Replace('\\', '/');
            string[] rawParts = value.Split('/');
            List<string> parts = new List<string>();
            foreach (string raw in rawParts)
            {
                if (raw.Length == 0 || raw == ".") continue;
                if (raw == "..")
                {
                    if (parts.Count > 0) parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                parts.Add(raw);
            }

            if (parts.Count == 0) return "/";
            StringBuilder sb = new StringBuilder();
            foreach (string part in parts)
            {
                sb.Append('/').Append(part);
            }
            if (directory) sb.Append('/');
            return sb.ToString();
        }

        private static string EscapeRemotePath(string normalizedPath)
        {
            if (normalizedPath == "/") return "/";
            StringBuilder sb = new StringBuilder();
            string[] parts = normalizedPath.Split('/');
            foreach (string part in parts)
            {
                if (part.Length == 0) continue;
                sb.Append('/').Append(Uri.EscapeDataString(part));
            }
            if (normalizedPath.EndsWith("/", StringComparison.Ordinal) && sb.Length > 0) sb.Append('/');
            return sb.Length == 0 ? "/" : sb.ToString();
        }

        public static bool IsValidRemoteName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name == "." || name == "..") return false;
            if (name.IndexOf('/') >= 0 || name.IndexOf('\0') >= 0) return false;
            return true;
        }

        public static string CombineRemotePath(string directory, string name)
        {
            if (!IsValidRemoteName(name)) throw new ArgumentException("The item name is not valid for a remote path.");
            return NormalizeRemoteDirectory(directory) + name;
        }

        public static string CombineRemoteDirectory(string directory, string name)
        {
            return CombineRemotePath(directory, name) + "/";
        }

        public static string GetParentRemoteDirectory(string directory)
        {
            string normalized = NormalizeRemoteDirectory(directory);
            if (normalized == "/") return "/";
            string trimmed = normalized.TrimEnd('/');
            int slash = trimmed.LastIndexOf('/');
            if (slash <= 0) return "/";
            return trimmed.Substring(0, slash + 1);
        }

        public static string SanitizeLocalFileName(string remoteName)
        {
            string name = string.IsNullOrEmpty(remoteName) ? "_" : remoteName;
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char c in name)
            {
                bool bad = false;
                for (int i = 0; i < invalid.Length; i++)
                {
                    if (invalid[i] == c) { bad = true; break; }
                }
                if (bad || c < 32) sb.Append('_');
                else sb.Append(c);
            }
            name = sb.ToString().TrimEnd(' ', '.');
            if (name.Length == 0 || name == "." || name == "..") name = "_";

            string upper = name.ToUpperInvariant();
            string stem = upper;
            int dot = stem.IndexOf('.');
            if (dot >= 0) stem = stem.Substring(0, dot);
            string[] reserved = new string[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            for (int i = 0; i < reserved.Length; i++)
            {
                if (string.Equals(stem, reserved[i], StringComparison.Ordinal))
                {
                    name = "_" + name;
                    break;
                }
            }
            if (name.Length > 200) name = name.Substring(0, 200);
            return name;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_trustRegistered)
            {
                _trustRegistered = false;
                string key = HostTrustKey(_site.Host);
                while (true)
                {
                    int current;
                    if (!TrustedHostCounts.TryGetValue(key, out current)) break;
                    if (current <= 1)
                    {
                        int removed;
                        if (TrustedHostCounts.TryRemove(key, out removed)) break;
                    }
                    else
                    {
                        if (TrustedHostCounts.TryUpdate(key, current - 1, current)) break;
                    }
                }
            }
        }
    }
}
