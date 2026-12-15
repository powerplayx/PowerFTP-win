using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace PowerFTP
{
    /// <summary>
    /// Raised when the built-in FTP/FTPS server cannot start. The message is suitable for
    /// display in the Serve window.
    /// </summary>
    public sealed class FtpServerStartException : Exception
    {
        public FtpServerStartException(string message) : base(message) { }
        public FtpServerStartException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>
    /// A small, dependency-free FTP/FTPS server intended for receiving files on a local
    /// network. It supports passive mode, authentication, uploads/downloads, folder
    /// navigation and basic file management. When started with a certificate it requires
    /// explicit TLS (AUTH TLS, PROT P) for logins and data transfers. The server never
    /// leaves its configured root folder and does not follow reparse points (symlinks or
    /// junctions) inside it.
    /// </summary>
    public sealed class LightFtpServer : IDisposable
    {
        private const int MaxSessions = 16;
        private readonly object _sync = new object();
        private readonly List<FtpSession> _sessions = new List<FtpSession>();
        private TcpListener _listener;
        private volatile bool _running;
        private string _rootPath = "";
        private string _username = "";
        private string _password = "";
        private int _port;
        private X509Certificate2 _certificate;

        /// <summary>Raised after an upload has been moved into place. The argument is the full local path.</summary>
        public event Action<string> FileReceived;
        /// <summary>Raised when the number of connected control sessions changes.</summary>
        public event Action<int> ClientsChanged;

        public bool IsRunning
        {
            get { return _running; }
        }

        public int Port
        {
            get { return _port; }
        }

        public string RootPath
        {
            get { return _rootPath; }
        }

        // Test hook that emulates FTP servers which omit dot files unless LIST -a is requested.
        internal bool HideDotFilesForTest { get; set; }
        // Test hook that emulates FTP servers which reject LIST -a but support MLSD.
        internal bool RejectListAForTest { get; set; }
        // Test hook that emulates servers without MLSD support.
        internal bool RejectMlsdForTest { get; set; }
        // Test hook that emulates vsftpd's strict LIST option parsing. A leading
        // space makes the whole argument a filter instead of an option.
        internal bool StrictListOptionSyntaxForTest { get; set; }

        public int ClientCount
        {
            get
            {
                lock (_sync) return _sessions.Count;
            }
        }

        public void Start(string rootPath, string username, string password, int port)
        {
            Start(rootPath, username, password, port, null);
        }

        public void Start(string rootPath, string username, string password, int port, X509Certificate2 certificate)
        {
            if (string.IsNullOrEmpty(rootPath)) throw new ArgumentException("A receive folder is required.", "rootPath");
            if (!Directory.Exists(rootPath)) throw new DirectoryNotFoundException("The receive folder does not exist.");
            if (string.IsNullOrEmpty(username)) throw new ArgumentException("A username is required.", "username");
            if (string.IsNullOrEmpty(password)) throw new ArgumentException("A password is required.", "password");
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException("port", "The port must be between 1 and 65535.");
            if (certificate != null && !certificate.HasPrivateKey) throw new ArgumentException("The FTPS certificate must have a private key.", "certificate");

            string fullRoot = Path.GetFullPath(rootPath);
            string trimmedUser = username.Trim();
            if (trimmedUser.Length == 0) throw new ArgumentException("A username is required.", "username");

            lock (_sync)
            {
                if (_running) throw new InvalidOperationException("The FTP server is already running.");
            }

            TcpListener listener = new TcpListener(IPAddress.Any, port);
            try
            {
                listener.Start(16);
            }
            catch (SocketException ex)
            {
                try { listener.Stop(); } catch { }
                throw new FtpServerStartException("Could not listen on port " + port.ToString(CultureInfo.InvariantCulture) + ". The port may already be in use. " + ex.Message, ex);
            }
            catch
            {
                try { listener.Stop(); } catch { }
                throw;
            }

            lock (_sync)
            {
                if (_running)
                {
                    try { listener.Stop(); } catch { }
                    throw new InvalidOperationException("The FTP server is already running.");
                }
                _rootPath = fullRoot;
                _username = trimmedUser;
                _password = password;
                _port = port;
                _certificate = certificate;
                _listener = listener;
                _running = true;
            }

            Thread accept = new Thread(delegate() { AcceptLoop(listener, fullRoot, trimmedUser, password, certificate); });
            accept.IsBackground = true;
            accept.Name = "PowerFTP FTP accept";
            accept.Start();
        }

        public void Stop()
        {
            TcpListener listener = null;
            List<FtpSession> sessions = null;
            lock (_sync)
            {
                if (!_running) return;
                _running = false;
                listener = _listener;
                _listener = null;
                sessions = new List<FtpSession>(_sessions);
                _sessions.Clear();
            }
            if (listener != null)
            {
                try { listener.Stop(); } catch { }
            }
            for (int i = 0; i < sessions.Count; i++)
            {
                try { sessions[i].Close(); } catch { }
            }
            RaiseClientsChanged(0);
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop(TcpListener listener, string rootPath, string username, string password, X509Certificate2 certificate)
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    if (!_running) break;
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }
                catch
                {
                    if (!_running) break;
                    continue;
                }
                if (client == null) continue;

                FtpSession session = null;
                bool tooMany = false;
                lock (_sync)
                {
                    if (!_running)
                    {
                        try { client.Close(); } catch { }
                        break;
                    }
                    if (_sessions.Count >= MaxSessions)
                    {
                        tooMany = true;
                    }
                    else
                    {
                        try
                        {
                            session = new FtpSession(this, client, rootPath, username, password, certificate);
                            _sessions.Add(session);
                        }
                        catch
                        {
                            try { client.Close(); } catch { }
                        }
                    }
                }
                if (tooMany)
                {
                    try
                    {
                        byte[] busy = Encoding.UTF8.GetBytes("421 Too many connections.\r\n");
                        client.GetStream().Write(busy, 0, busy.Length);
                    }
                    catch { }
                    try { client.Close(); } catch { }
                    continue;
                }
                if (session == null) continue;
                RaiseClientsChanged(ClientCount);
                Thread thread = new Thread(session.Run);
                thread.IsBackground = true;
                thread.Name = "PowerFTP FTP session";
                thread.Start();
            }
        }

        private void SessionEnded(FtpSession session)
        {
            bool removed = false;
            lock (_sync)
            {
                removed = _sessions.Remove(session);
            }
            if (removed) RaiseClientsChanged(ClientCount);
        }

        private void RaiseFileReceived(string path)
        {
            Action<string> handler = FileReceived;
            if (handler == null) return;
            try { handler(path); } catch { }
        }

        private void RaiseClientsChanged(int count)
        {
            Action<int> handler = ClientsChanged;
            if (handler == null) return;
            try { handler(count); } catch { }
        }

        /// <summary>
        /// One FTP control connection. All protocol work for this connection happens on
        /// the session's own background thread.
        /// </summary>
        private sealed class FtpSession
        {
            private const int BufferSize = 65536;
            private const int DataTimeoutMs = 30000;
            private const int DataSocketTimeoutMs = 60000;
            private const int MaxCommandLength = 8192;
            private const int MaxFailedLogins = 5;

            private readonly LightFtpServer _owner;
            private readonly TcpClient _control;
            private readonly string _rootPath;
            private readonly string _rootWithSeparator;
            private readonly string _username;
            private readonly string _password;
            private readonly X509Certificate2 _certificate;
            private readonly object _dataSync = new object();

            private NetworkStream _controlStream;
            private SslStream _controlSsl;
            private StreamReader _reader;
            private StreamWriter _writer;
            private TcpListener _passiveListener;
            private TcpListener _activeDataListener;
            private TcpClient _activeDataClient;
            private bool _authenticated;
            private string _pendingUser = "";
            private string _currentDirectory = "/";
            private string _renameFromVirtual;
            private int _failedLogins;
            private bool _tlsActive;
            private bool _protPrivate;
            private volatile bool _closed;

            public FtpSession(LightFtpServer owner, TcpClient client, string rootPath, string username, string password, X509Certificate2 certificate)
            {
                _owner = owner;
                _control = client;
                _rootPath = Path.GetFullPath(rootPath);
                _rootWithSeparator = _rootPath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    ? _rootPath : _rootPath + Path.DirectorySeparatorChar;
                _username = username;
                _password = password;
                _certificate = certificate;
                _control.NoDelay = true;
                _control.ReceiveTimeout = 600000;
                _control.SendTimeout = 30000;
            }

            public void Run()
            {
                try
                {
                    _controlStream = _control.GetStream();
                    _reader = new StreamReader(_controlStream, new UTF8Encoding(false), false, 4096, true);
                    _writer = new StreamWriter(_controlStream, new UTF8Encoding(false), 4096, true);
                    _writer.NewLine = "\r\n";
                    _writer.AutoFlush = true;
                    Send("220 PowerFTP Serve ready. Login required.");
                    while (!_closed)
                    {
                        string line = null;
                        try
                        {
                            line = _reader.ReadLine();
                        }
                        catch (IOException) { break; }
                        catch (ObjectDisposedException) { break; }
                        catch (SocketException) { break; }
                        if (line == null) break;
                        if (!ProcessLine(line)) break;
                    }
                }
                catch (IOException) { }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                catch
                {
                }
                finally
                {
                    Close();
                    _owner.SessionEnded(this);
                }
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                CloseDataChannels();
                try { if (_reader != null) _reader.Dispose(); } catch { }
                try { if (_writer != null) _writer.Dispose(); } catch { }
                try { if (_controlSsl != null) _controlSsl.Dispose(); } catch { }
                try { if (_control != null) _control.Close(); } catch { }
            }

            private bool ProcessLine(string line)
            {
                if (line.Length > MaxCommandLength)
                {
                    Send("500 Command line too long.");
                    return true;
                }
                if (line.Length == 0)
                {
                    Send("500 Empty command.");
                    return true;
                }
                string command;
                string rawArg;
                int space = line.IndexOf(' ');
                if (space < 0)
                {
                    command = line;
                    rawArg = "";
                }
                else
                {
                    command = line.Substring(0, space);
                    rawArg = line.Substring(space + 1);
                }
                command = command.ToUpperInvariant();
                string arg = rawArg.Trim();
                try
                {
                    return Dispatch(command, rawArg, arg);
                }
                catch (Exception ex)
                {
                    try { Send("451 Requested action aborted: " + Sanitize(ex.Message)); } catch { }
                    return true;
                }
            }

            private bool Dispatch(string command, string rawArg, string arg)
            {
                if ((command == "USER" || command == "PASS") && _certificate != null && !_tlsActive)
                {
                    Send("534 Policy requires TLS. Send AUTH TLS first.");
                    return true;
                }
                if (command == "USER")
                {
                    _authenticated = false;
                    _pendingUser = arg;
                    Send("331 Password required.");
                    return true;
                }
                if (command == "PASS")
                {
                    if (_pendingUser.Length == 0)
                    {
                        Send("503 Login with USER first.");
                        return true;
                    }
                    bool ok = string.Equals(_pendingUser, _username, StringComparison.Ordinal)
                        && string.Equals(rawArg, _password, StringComparison.Ordinal);
                    if (ok)
                    {
                        _authenticated = true;
                        _pendingUser = "";
                        _failedLogins = 0;
                        Send("230 Login successful.");
                    }
                    else
                    {
                        _authenticated = false;
                        _failedLogins++;
                        if (_failedLogins >= MaxFailedLogins)
                        {
                            Send("421 Too many failed login attempts.");
                            return false;
                        }
                        Thread.Sleep(300);
                        Send("530 Login incorrect.");
                    }
                    return true;
                }
                if (command == "QUIT")
                {
                    Send("221 Goodbye.");
                    return false;
                }
                if (command == "NOOP")
                {
                    Send("200 OK.");
                    return true;
                }
                if (command == "SYST")
                {
                    Send("215 UNIX Type: L8");
                    return true;
                }
                if (command == "FEAT")
                {
                    _writer.WriteLine("211-Features:");
                    if (_certificate != null)
                    {
                        _writer.WriteLine(" AUTH TLS");
                        _writer.WriteLine(" PBSZ");
                        _writer.WriteLine(" PROT");
                    }
                    _writer.WriteLine(" UTF8");
                    _writer.WriteLine(" SIZE");
                    _writer.WriteLine(" MDTM");
                    _writer.WriteLine(" PASV");
                    _writer.WriteLine(" EPSV");
                    if (!_owner.RejectMlsdForTest) _writer.WriteLine(" MLSD");
                    _writer.WriteLine("211 End");
                    return true;
                }
                if (command == "OPTS")
                {
                    if (arg.StartsWith("UTF8", StringComparison.OrdinalIgnoreCase)) Send("200 UTF8 enabled.");
                    else Send("501 Option not supported.");
                    return true;
                }
                if (command == "AUTH" || command == "PBSZ" || command == "PROT")
                {
                    if (command == "AUTH")
                    {
                        if (_certificate == null)
                        {
                            Send("502 TLS is not supported by PowerFTP Serve.");
                            return true;
                        }
                        if (_tlsActive)
                        {
                            Send("503 TLS is already active.");
                            return true;
                        }
                        string authType = arg.ToUpperInvariant();
                        if (authType != "TLS" && authType != "SSL")
                        {
                            Send("504 Unsupported AUTH type. Use AUTH TLS.");
                            return true;
                        }
                        Send("234 AUTH TLS successful. Proceeding with TLS handshake.");
                        return UpgradeControlToTls();
                    }
                    if (!_tlsActive)
                    {
                        Send("503 " + command + " requires AUTH TLS.");
                        return true;
                    }
                    if (command == "PBSZ")
                    {
                        Send("200 PBSZ=0");
                        return true;
                    }
                    string protection = arg.ToUpperInvariant();
                    if (protection == "P")
                    {
                        _protPrivate = true;
                        Send("200 Protection level set to Private.");
                    }
                    else if (protection == "C")
                    {
                        _protPrivate = false;
                        Send("200 Protection level set to Clear.");
                    }
                    else
                    {
                        Send("504 Protection level not supported.");
                    }
                    return true;
                }
                if (command == "CLNT")
                {
                    Send("200 Client name noted.");
                    return true;
                }
                if (command == "HELP")
                {
                    Send("214 Commands: AUTH PBSZ PROT USER PASS QUIT NOOP SYST FEAT OPTS PWD CWD CDUP TYPE MODE STRU PASV EPSV LIST NLST MLSD RETR STOR SIZE MDTM DELE MKD RMD RNFR RNTO ABOR.");
                    return true;
                }
                if (command == "STAT")
                {
                    Send("211 PowerFTP Serve");
                    return true;
                }
                if (command == "TYPE")
                {
                    string type = arg.ToUpperInvariant();
                    if (type == "I" || type == "A" || type == "L 8" || type == "L8")
                    {
                        Send("200 Type set to " + (type.Length > 0 ? type.Substring(0, 1) : "I") + ".");
                    }
                    else
                    {
                        Send("504 Type not supported.");
                    }
                    return true;
                }
                if (command == "MODE")
                {
                    if (string.Equals(arg, "S", StringComparison.OrdinalIgnoreCase)) Send("200 Mode set to S.");
                    else Send("504 Mode not supported.");
                    return true;
                }
                if (command == "STRU")
                {
                    if (string.Equals(arg, "F", StringComparison.OrdinalIgnoreCase)) Send("200 Structure set to F.");
                    else Send("504 Structure not supported.");
                    return true;
                }
                if (command == "ALLO")
                {
                    Send("202 Allocation not necessary.");
                    return true;
                }

                if (!_authenticated)
                {
                    Send("530 Not logged in.");
                    return true;
                }

                if (command == "PWD" || command == "XPWD")
                {
                    Send("257 " + QuotePath(_currentDirectory) + " is the current directory.");
                    return true;
                }
                if (command == "CWD" || command == "XCWD")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (TryResolveVirtual(virtualPath, out localPath, out error) && Directory.Exists(localPath))
                    {
                        _currentDirectory = virtualPath;
                        Send("250 Directory changed.");
                    }
                    else
                    {
                        Send("550 Failed to change directory.");
                    }
                    return true;
                }
                if (command == "CDUP" || command == "XCUP")
                {
                    string parent = NormalizeVirtualPath("..", _currentDirectory);
                    string localPath;
                    string error;
                    if (TryResolveVirtual(parent, out localPath, out error) && Directory.Exists(localPath))
                    {
                        _currentDirectory = parent;
                        Send("250 Directory changed.");
                    }
                    else
                    {
                        Send("550 Failed to change directory.");
                    }
                    return true;
                }
                if (command == "PASV")
                {
                    IPAddress local = GetControlLocalAddress();
                    if (local == null || local.AddressFamily != AddressFamily.InterNetwork)
                    {
                        Send("522 Network protocol not supported, use EPSV.");
                        return true;
                    }
                    int passivePort = OpenPassiveListener();
                    if (passivePort <= 0)
                    {
                        Send("425 Could not open passive data port.");
                        return true;
                    }
                    byte[] address = local.GetAddressBytes();
                    Send("227 Entering Passive Mode (" + address[0].ToString(CultureInfo.InvariantCulture) + ","
                        + address[1].ToString(CultureInfo.InvariantCulture) + "," + address[2].ToString(CultureInfo.InvariantCulture) + ","
                        + address[3].ToString(CultureInfo.InvariantCulture) + "," + (passivePort / 256).ToString(CultureInfo.InvariantCulture) + ","
                        + (passivePort % 256).ToString(CultureInfo.InvariantCulture) + ").");
                    return true;
                }
                if (command == "EPSV")
                {
                    int passivePort = OpenPassiveListener();
                    if (passivePort <= 0)
                    {
                        Send("425 Could not open passive data port.");
                        return true;
                    }
                    Send("229 Entering Extended Passive Mode (|||" + passivePort.ToString(CultureInfo.InvariantCulture) + "|).");
                    return true;
                }
                if (command == "PORT" || command == "EPRT")
                {
                    ClosePassiveListener();
                    Send("502 Active mode is not supported. Enable passive mode on the client.");
                    return true;
                }
                if (command == "LIST" || command == "NLST")
                {
                    if (!RequirePrivateData()) return true;
                    return HandleListing(command == "NLST", arg);
                }
                if (command == "MLSD")
                {
                    if (!RequirePrivateData()) return true;
                    if (_owner.RejectMlsdForTest)
                    {
                        Send("500 Unknown command.");
                        return true;
                    }
                    return HandleMlsd(arg);
                }
                if (command == "STOR")
                {
                    if (!RequirePrivateData()) return true;
                    return HandleStor(arg);
                }
                if (command == "RETR")
                {
                    if (!RequirePrivateData()) return true;
                    return HandleRetr(arg);
                }
                if (command == "SIZE")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (TryResolveVirtual(virtualPath, out localPath, out error) && File.Exists(localPath))
                    {
                        try
                        {
                            Send("213 " + new FileInfo(localPath).Length.ToString(CultureInfo.InvariantCulture));
                        }
                        catch
                        {
                            Send("550 Could not get file size.");
                        }
                    }
                    else
                    {
                        Send("550 Could not get file size.");
                    }
                    return true;
                }
                if (command == "MDTM")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (TryResolveVirtual(virtualPath, out localPath, out error) && File.Exists(localPath))
                    {
                        try
                        {
                            Send("213 " + File.GetLastWriteTimeUtc(localPath).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));
                        }
                        catch
                        {
                            Send("550 Could not get modification time.");
                        }
                    }
                    else
                    {
                        Send("550 Could not get modification time.");
                    }
                    return true;
                }
                if (command == "DELE")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (!TryResolveVirtual(virtualPath, out localPath, out error) || IsRootPath(virtualPath) || !File.Exists(localPath))
                    {
                        Send("550 Could not delete file.");
                        return true;
                    }
                    try
                    {
                        ClearReadOnly(localPath);
                        File.Delete(localPath);
                        Send("250 File deleted.");
                    }
                    catch
                    {
                        Send("550 Could not delete file.");
                    }
                    return true;
                }
                if (command == "MKD" || command == "XMKD")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (!TryResolveVirtual(virtualPath, out localPath, out error) || IsRootPath(virtualPath) || Directory.Exists(localPath) || File.Exists(localPath))
                    {
                        Send("550 Could not create directory.");
                        return true;
                    }
                    string parent = Path.GetDirectoryName(localPath);
                    if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                    {
                        Send("550 Parent directory does not exist.");
                        return true;
                    }
                    try
                    {
                        Directory.CreateDirectory(localPath);
                        Send("257 " + QuotePath(virtualPath) + " created.");
                    }
                    catch
                    {
                        Send("550 Could not create directory.");
                    }
                    return true;
                }
                if (command == "RMD" || command == "XRMD")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (!TryResolveVirtual(virtualPath, out localPath, out error) || IsRootPath(virtualPath) || !Directory.Exists(localPath))
                    {
                        Send("550 Could not remove directory.");
                        return true;
                    }
                    try
                    {
                        ClearReadOnly(localPath);
                        Directory.Delete(localPath, false);
                        Send("250 Directory removed.");
                    }
                    catch
                    {
                        Send("550 Could not remove directory.");
                    }
                    return true;
                }
                if (command == "RNFR")
                {
                    string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                    string localPath;
                    string error;
                    if (!TryResolveVirtual(virtualPath, out localPath, out error) || IsRootPath(virtualPath) || (!File.Exists(localPath) && !Directory.Exists(localPath)))
                    {
                        _renameFromVirtual = null;
                        Send("550 File or directory not found.");
                        return true;
                    }
                    _renameFromVirtual = virtualPath;
                    Send("350 Ready for RNTO.");
                    return true;
                }
                if (command == "RNTO")
                {
                    if (string.IsNullOrEmpty(_renameFromVirtual))
                    {
                        Send("503 RNFR required first.");
                        return true;
                    }
                    string sourceVirtual = _renameFromVirtual;
                    _renameFromVirtual = null;
                    string sourceLocal;
                    string targetLocal;
                    string error;
                    string targetVirtual = NormalizeVirtualPath(arg, _currentDirectory);
                    if (!TryResolveVirtual(sourceVirtual, out sourceLocal, out error))
                    {
                        Send("550 Rename failed.");
                        return true;
                    }
                    if (!TryResolveVirtual(targetVirtual, out targetLocal, out error) || IsRootPath(targetVirtual) || File.Exists(targetLocal) || Directory.Exists(targetLocal))
                    {
                        Send("550 Rename failed.");
                        return true;
                    }
                    try
                    {
                        if (Directory.Exists(sourceLocal)) Directory.Move(sourceLocal, targetLocal);
                        else File.Move(sourceLocal, targetLocal);
                        Send("250 Rename successful.");
                    }
                    catch
                    {
                        Send("550 Rename failed.");
                    }
                    return true;
                }
                if (command == "ABOR")
                {
                    ClosePassiveListener();
                    Send("226 Abort successful.");
                    return true;
                }
                if (command == "REST" || command == "APPE" || command == "STOU")
                {
                    Send("502 Command not supported by PowerFTP Serve.");
                    return true;
                }

                Send("502 Command not implemented.");
                return true;
            }

            private bool HandleListing(bool namesOnly, string arg)
            {
                string targetArg = arg;
                bool leadingSpaceOption = targetArg.Length > 0 && targetArg[0] == ' ';
                bool includeHidden = false;
                if (targetArg.Length > 0)
                {
                    string[] tokens = targetArg.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    List<string> pathParts = new List<string>();
                    bool pathStarted = false;
                    for (int i = 0; i < tokens.Length; i++)
                    {
                        if (!pathStarted && tokens[i].StartsWith("-", StringComparison.Ordinal))
                        {
                            if (tokens[i].IndexOf('a') > 0) includeHidden = true;
                            continue;
                        }
                        pathStarted = true;
                        pathParts.Add(tokens[i]);
                    }
                    targetArg = pathParts.Count == 0 ? "" : string.Join(" ", pathParts.ToArray());
                }
                if (leadingSpaceOption && _owner.StrictListOptionSyntaxForTest)
                {
                    includeHidden = false;
                }
                if (includeHidden && _owner.RejectListAForTest)
                {
                    Send("550 List -a is not supported by this server.");
                    return true;
                }
                string virtualPath = NormalizeVirtualPath(targetArg, _currentDirectory);
                string localPath;
                string error;
                if (!TryResolveVirtual(virtualPath, out localPath, out error))
                {
                    Send("550 Failed to list directory.");
                    return true;
                }
                string listing = BuildListing(localPath, namesOnly, includeHidden);
                if (listing == null)
                {
                    Send("550 Failed to list directory.");
                    return true;
                }
                TcpListener listener = TakePassiveListener();
                if (listener == null)
                {
                    Send("425 Use PASV or EPSV first.");
                    return true;
                }
                Send("150 Here comes the directory listing.");
                TcpClient data = AcceptData(listener);
                if (data == null)
                {
                    Send("425 Could not open data connection.");
                    return true;
                }
                try
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(listing);
                    using (Stream stream = OpenDataStream(data))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();
                    }
                    Send("226 Directory send OK.");
                }
                catch
                {
                    Send("426 Connection closed; transfer aborted.");
                }
                finally
                {
                    ReleaseDataClient(data);
                }
                return true;
            }

            private bool HandleMlsd(string arg)
            {
                string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                string localPath;
                string error;
                if (!TryResolveVirtual(virtualPath, out localPath, out error))
                {
                    Send("550 Failed to list directory.");
                    return true;
                }
                string listing = BuildMlsdListing(localPath);
                if (listing == null)
                {
                    Send("550 Failed to list directory.");
                    return true;
                }
                TcpListener listener = TakePassiveListener();
                if (listener == null)
                {
                    Send("425 Use PASV or EPSV first.");
                    return true;
                }
                Send("150 Here comes the directory listing.");
                TcpClient data = AcceptData(listener);
                if (data == null)
                {
                    Send("425 Could not open data connection.");
                    return true;
                }
                try
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(listing);
                    using (Stream stream = OpenDataStream(data))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();
                    }
                    Send("226 Directory send OK.");
                }
                catch
                {
                    Send("426 Connection closed; transfer aborted.");
                }
                finally
                {
                    ReleaseDataClient(data);
                }
                return true;
            }

            private bool HandleStor(string arg)
            {
                string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                string localPath;
                string error;
                if (!TryResolveVirtual(virtualPath, out localPath, out error) || Directory.Exists(localPath))
                {
                    Send("550 Could not create file.");
                    return true;
                }
                string parent = Path.GetDirectoryName(localPath);
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
                {
                    Send("553 Parent directory does not exist.");
                    return true;
                }
                TcpListener listener = TakePassiveListener();
                if (listener == null)
                {
                    Send("425 Use PASV or EPSV first.");
                    return true;
                }
                string tempPath = Path.Combine(parent, "." + Path.GetFileName(localPath) + ".powerftp-" + Guid.NewGuid().ToString("N") + ".part");
                FileStream target = null;
                try
                {
                    target = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.SequentialScan);
                }
                catch
                {
                    try { listener.Stop(); } catch { }
                    Send("550 Could not create file.");
                    return true;
                }
                Send("150 Ok to send data.");
                TcpClient data = AcceptData(listener);
                if (data == null)
                {
                    try { target.Dispose(); } catch { }
                    TryDeleteFile(tempPath);
                    Send("425 Could not open data connection.");
                    return true;
                }
                bool completed = false;
                try
                {
                    using (Stream stream = OpenDataStream(data))
                    {
                        byte[] buffer = new byte[BufferSize];
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            target.Write(buffer, 0, read);
                        }
                    }
                    completed = true;
                }
                catch
                {
                    Send("426 Connection closed; transfer aborted.");
                }
                finally
                {
                    try { target.Dispose(); } catch { }
                    ReleaseDataClient(data);
                }
                if (!completed)
                {
                    TryDeleteFile(tempPath);
                    return true;
                }
                if (_closed)
                {
                    TryDeleteFile(tempPath);
                    return true;
                }
                bool targetExisted = File.Exists(localPath);
                try
                {
                    if (targetExisted)
                    {
                        // ReplaceFile can be denied by endpoint-protection tools and some
                        // redirected folders. Keep the old file under a temporary name until
                        // the new upload is safely in place, then remove the old copy.
                        string backup = localPath + ".powerftp-old-" + Guid.NewGuid().ToString("N");
                        File.Move(localPath, backup);
                        try
                        {
                            File.Move(tempPath, localPath);
                        }
                        catch
                        {
                            try
                            {
                                if (!File.Exists(localPath)) File.Move(backup, localPath);
                            }
                            catch { }
                            throw;
                        }
                        TryDeleteFile(backup);
                    }
                    else
                    {
                        File.Move(tempPath, localPath);
                    }
                }
                catch
                {
                    TryDeleteFile(tempPath);
                    Send("550 Could not finalize uploaded file.");
                    return true;
                }
                Send("226 Transfer complete.");
                _owner.RaiseFileReceived(localPath);
                return true;
            }

            private bool HandleRetr(string arg)
            {
                string virtualPath = NormalizeVirtualPath(arg, _currentDirectory);
                string localPath;
                string error;
                if (!TryResolveVirtual(virtualPath, out localPath, out error) || !File.Exists(localPath))
                {
                    Send("550 Could not open file.");
                    return true;
                }
                TcpListener listener = TakePassiveListener();
                if (listener == null)
                {
                    Send("425 Use PASV or EPSV first.");
                    return true;
                }
                FileStream source = null;
                try
                {
                    source = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.SequentialScan);
                }
                catch
                {
                    try { listener.Stop(); } catch { }
                    Send("550 Could not open file.");
                    return true;
                }
                Send("150 Opening data connection.");
                TcpClient data = AcceptData(listener);
                if (data == null)
                {
                    try { source.Dispose(); } catch { }
                    Send("425 Could not open data connection.");
                    return true;
                }
                try
                {
                    using (Stream stream = OpenDataStream(data))
                    {
                        byte[] buffer = new byte[BufferSize];
                        int read;
                        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            stream.Write(buffer, 0, read);
                        }
                        stream.Flush();
                    }
                    Send("226 Transfer complete.");
                }
                catch
                {
                    Send("426 Connection closed; transfer aborted.");
                }
                finally
                {
                    try { source.Dispose(); } catch { }
                    ReleaseDataClient(data);
                }
                return true;
            }

            private string BuildListing(string localPath, bool namesOnly, bool includeHidden)
            {
                try
                {
                    StringBuilder builder = new StringBuilder();
                    if (Directory.Exists(localPath))
                    {
                        string[] entries = Directory.GetFileSystemEntries(localPath);
                        Array.Sort(entries, delegate(string a, string b)
                        {
                            return StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(a), Path.GetFileName(b));
                        });
                        for (int i = 0; i < entries.Length; i++)
                        {
                            string entry = entries[i];
                            string name = Path.GetFileName(entry);
                            if (!IsSafeSegment(name)) continue;
                            if (_owner.HideDotFilesForTest && !includeHidden && name.StartsWith(".", StringComparison.Ordinal)) continue;
                            FileAttributes attributes;
                            try { attributes = File.GetAttributes(entry); }
                            catch { continue; }
                            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                            if (namesOnly) builder.Append(name).Append("\r\n");
                            else builder.Append(FormatListingEntry(name, entry, isDirectory)).Append("\r\n");
                        }
                    }
                    else if (File.Exists(localPath))
                    {
                        string name = Path.GetFileName(localPath);
                        if (!IsSafeSegment(name)) return null;
                        if (namesOnly) builder.Append(name).Append("\r\n");
                        else builder.Append(FormatListingEntry(name, localPath, false)).Append("\r\n");
                    }
                    else
                    {
                        return null;
                    }
                    return builder.ToString();
                }
                catch
                {
                    return null;
                }
            }

            private string BuildMlsdListing(string localPath)
            {
                try
                {
                    StringBuilder builder = new StringBuilder();
                    if (Directory.Exists(localPath))
                    {
                        string[] entries = Directory.GetFileSystemEntries(localPath);
                        Array.Sort(entries, delegate(string a, string b)
                        {
                            return StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(a), Path.GetFileName(b));
                        });
                        for (int i = 0; i < entries.Length; i++)
                        {
                            string entry = entries[i];
                            string name = Path.GetFileName(entry);
                            if (!IsSafeSegment(name)) continue;
                            FileAttributes attributes;
                            try { attributes = File.GetAttributes(entry); }
                            catch { continue; }
                            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                            long size = 0;
                            DateTime modified = DateTime.UtcNow;
                            if (isDirectory)
                            {
                                DateTime dirTime = Directory.GetLastWriteTimeUtc(entry);
                                if (dirTime != DateTime.MinValue) modified = dirTime;
                            }
                            else
                            {
                                FileInfo info = new FileInfo(entry);
                                size = info.Length;
                                if (info.LastWriteTimeUtc != DateTime.MinValue) modified = info.LastWriteTimeUtc;
                            }
                            builder.Append("type=").Append(isDirectory ? "dir" : "file")
                                .Append(";size=").Append(size.ToString(CultureInfo.InvariantCulture))
                                .Append(";modify=").Append(modified.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture))
                                .Append("; ").Append(name).Append("\r\n");
                        }
                    }
                    else if (File.Exists(localPath))
                    {
                        string name = Path.GetFileName(localPath);
                        if (!IsSafeSegment(name)) return null;
                        FileInfo info = new FileInfo(localPath);
                        builder.Append("type=file;size=")
                            .Append(info.Length.ToString(CultureInfo.InvariantCulture))
                            .Append(";modify=")
                            .Append(info.LastWriteTimeUtc.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture))
                            .Append("; ").Append(name).Append("\r\n");
                    }
                    else
                    {
                        return null;
                    }
                    return builder.ToString();
                }
                catch
                {
                    return null;
                }
            }

            private static string FormatListingEntry(string name, string fullPath, bool isDirectory)
            {
                long size = 0;
                DateTime modified = DateTime.Now;
                try
                {
                    if (isDirectory)
                    {
                        DateTime dirTime = Directory.GetLastWriteTime(fullPath);
                        if (dirTime != DateTime.MinValue) modified = dirTime;
                    }
                    else
                    {
                        FileInfo info = new FileInfo(fullPath);
                        size = info.Length;
                        if (info.LastWriteTime != DateTime.MinValue) modified = info.LastWriteTime;
                    }
                }
                catch
                {
                }
                string dateText;
                try
                {
                    double age = (DateTime.Now - modified).TotalSeconds;
                    if (age > -15552000 && age < 15552000)
                        dateText = modified.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture);
                    else
                        dateText = modified.ToString("MMM dd  yyyy", CultureInfo.InvariantCulture);
                }
                catch
                {
                    dateText = DateTime.Now.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture);
                }
                string permissions = isDirectory ? "drwxr-xr-x" : "-rw-r--r--";
                return permissions + " 1 " + ListingOwner() + " group " + size.ToString(CultureInfo.InvariantCulture) + " " + dateText + " " + name;
            }

            private static string ListingOwner()
            {
                string owner = "";
                try { owner = Environment.UserName; } catch { }
                owner = (owner ?? "").Trim().Replace(' ', '_').Replace('\t', '_');
                return owner.Length > 0 ? owner : "ftp";
            }

            private int OpenPassiveListener()
            {
                ClosePassiveListener();
                IPAddress local = GetControlLocalAddress();
                if (local == null) return 0;
                TcpListener listener = null;
                try
                {
                    listener = new TcpListener(local, 0);
                    listener.Start(1);
                }
                catch
                {
                    try { if (listener != null) listener.Stop(); } catch { }
                    return 0;
                }
                lock (_dataSync)
                {
                    if (_closed)
                    {
                        try { listener.Stop(); } catch { }
                        return 0;
                    }
                    _passiveListener = listener;
                }
                try
                {
                    return ((IPEndPoint)listener.LocalEndpoint).Port;
                }
                catch
                {
                    ClosePassiveListener();
                    return 0;
                }
            }

            private TcpListener TakePassiveListener()
            {
                lock (_dataSync)
                {
                    if (_closed) return null;
                    TcpListener listener = _passiveListener;
                    _passiveListener = null;
                    if (listener != null) _activeDataListener = listener;
                    return listener;
                }
            }

            private void ClosePassiveListener()
            {
                TcpListener listener;
                lock (_dataSync)
                {
                    listener = _passiveListener;
                    _passiveListener = null;
                }
                if (listener != null)
                {
                    try { listener.Stop(); } catch { }
                }
            }

            private void CloseDataChannels()
            {
                TcpListener passive;
                TcpListener activeListener;
                TcpClient activeClient;
                lock (_dataSync)
                {
                    passive = _passiveListener;
                    _passiveListener = null;
                    activeListener = _activeDataListener;
                    _activeDataListener = null;
                    activeClient = _activeDataClient;
                    _activeDataClient = null;
                }
                if (passive != null)
                {
                    try { passive.Stop(); } catch { }
                }
                if (activeListener != null)
                {
                    try { activeListener.Stop(); } catch { }
                }
                if (activeClient != null)
                {
                    try { activeClient.Close(); } catch { }
                }
            }

            private void ReleaseDataClient(TcpClient data)
            {
                if (data == null) return;
                lock (_dataSync)
                {
                    if (object.ReferenceEquals(_activeDataClient, data)) _activeDataClient = null;
                }
                try { data.Close(); } catch { }
            }

            private TcpClient AcceptData(TcpListener listener)
            {
                try
                {
                    DateTime deadline = DateTime.UtcNow.AddMilliseconds(DataTimeoutMs);
                    IPAddress expected = GetControlRemoteAddress();
                    while (true)
                    {
                        int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                        if (remaining <= 0) return null;
                        IAsyncResult accepted = listener.BeginAcceptTcpClient(null, null);
                        if (!accepted.AsyncWaitHandle.WaitOne(remaining)) return null;
                        TcpClient candidate;
                        try
                        {
                            candidate = listener.EndAcceptTcpClient(accepted);
                        }
                        catch
                        {
                            return null;
                        }
                        if (candidate == null) continue;
                        IPAddress remote = null;
                        try { remote = ((IPEndPoint)candidate.Client.RemoteEndPoint).Address; } catch { }
                        if (expected == null || remote == null || SameAddress(expected, remote))
                        {
                            bool closedNow;
                            lock (_dataSync)
                            {
                                closedNow = _closed;
                                if (!closedNow)
                                {
                                    _activeDataClient = candidate;
                                    _activeDataListener = null;
                                }
                            }
                            if (closedNow)
                            {
                                try { candidate.Close(); } catch { }
                                return null;
                            }
                            try
                            {
                                candidate.NoDelay = true;
                                candidate.ReceiveTimeout = DataSocketTimeoutMs;
                                candidate.SendTimeout = DataSocketTimeoutMs;
                            }
                            catch { }
                            return candidate;
                        }
                        try { candidate.Close(); } catch { }
                    }
                }
                catch
                {
                    return null;
                }
                finally
                {
                    try { listener.Stop(); } catch { }
                    lock (_dataSync)
                    {
                        if (object.ReferenceEquals(_activeDataListener, listener)) _activeDataListener = null;
                    }
                }
            }

            private IPAddress GetControlLocalAddress()
            {
                try
                {
                    IPEndPoint endpoint = _control.Client.LocalEndPoint as IPEndPoint;
                    if (endpoint == null) return null;
                    IPAddress address = endpoint.Address;
                    if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
                    return address;
                }
                catch
                {
                    return null;
                }
            }

            private IPAddress GetControlRemoteAddress()
            {
                try
                {
                    IPEndPoint endpoint = _control.Client.RemoteEndPoint as IPEndPoint;
                    if (endpoint == null) return null;
                    IPAddress address = endpoint.Address;
                    if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
                    return address;
                }
                catch
                {
                    return null;
                }
            }

            private static bool SameAddress(IPAddress a, IPAddress b)
            {
                if (a == null || b == null) return false;
                if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
                if (b.IsIPv4MappedToIPv6) b = b.MapToIPv4();
                return a.Equals(b);
            }

            private static string QuotePath(string path)
            {
                return "\"" + (path ?? "/").Replace("\"", "\"\"") + "\"";
            }

            private static string Sanitize(string message)
            {
                if (string.IsNullOrEmpty(message)) return "Unknown error.";
                return message.Replace("\r", " ").Replace("\n", " ");
            }

            private static bool IsRootPath(string virtualPath)
            {
                return string.IsNullOrEmpty(virtualPath) || virtualPath == "/";
            }

            private static string NormalizeVirtualPath(string arg, string baseDirectory)
            {
                string raw = (arg ?? "").Replace('\\', '/');
                string baseDir = string.IsNullOrEmpty(baseDirectory) ? "/" : baseDirectory;
                string combined;
                if (raw.Length == 0) combined = baseDir;
                else if (raw[0] == '/') combined = raw;
                else combined = (baseDir == "/" ? "/" : baseDir + "/") + raw;
                string[] parts = combined.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                List<string> stack = new List<string>();
                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    if (part == ".") continue;
                    if (part == "..")
                    {
                        if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                        continue;
                    }
                    stack.Add(part);
                }
                if (stack.Count == 0) return "/";
                return "/" + string.Join("/", stack.ToArray());
            }

            private bool TryResolveVirtual(string virtualPath, out string localPath, out string error)
            {
                localPath = _rootPath;
                error = "";
                if (string.IsNullOrEmpty(virtualPath)) virtualPath = "/";
                string trimmed = virtualPath.Trim('/');
                string[] parts = trimmed.Length == 0 ? new string[0] : trimmed.Split('/');
                string current = _rootPath;
                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    if (!IsSafeSegment(part))
                    {
                        error = "Invalid path.";
                        return false;
                    }
                    current = Path.Combine(current, part);
                    if (!IsInsideRoot(current))
                    {
                        error = "Invalid path.";
                        return false;
                    }
                    bool exists;
                    FileAttributes attributes = TryGetAttributes(current, out exists);
                    if (exists && (attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        error = "Links are not allowed.";
                        return false;
                    }
                    if (!exists)
                    {
                        // Nothing below this point can exist either. The caller's existence
                        // checks decide whether the requested command is valid.
                        for (int j = i + 1; j < parts.Length; j++)
                        {
                            if (!IsSafeSegment(parts[j]))
                            {
                                error = "Invalid path.";
                                return false;
                            }
                            current = Path.Combine(current, parts[j]);
                            if (!IsInsideRoot(current))
                            {
                                error = "Invalid path.";
                                return false;
                            }
                        }
                        localPath = current;
                        return true;
                    }
                }
                localPath = current;
                return true;
            }

            private static FileAttributes TryGetAttributes(string path, out bool exists)
            {
                try
                {
                    exists = true;
                    return File.GetAttributes(path);
                }
                catch (FileNotFoundException)
                {
                    exists = false;
                    return 0;
                }
                catch (DirectoryNotFoundException)
                {
                    exists = false;
                    return 0;
                }
                catch (IOException)
                {
                    exists = false;
                    return 0;
                }
                catch (UnauthorizedAccessException)
                {
                    exists = false;
                    return 0;
                }
            }

            private bool IsInsideRoot(string fullPath)
            {
                if (string.Equals(fullPath, _rootPath, StringComparison.OrdinalIgnoreCase)) return true;
                return fullPath.StartsWith(_rootWithSeparator, StringComparison.OrdinalIgnoreCase);
            }

            private static bool IsSafeSegment(string segment)
            {
                if (string.IsNullOrEmpty(segment)) return false;
                if (segment == "." || segment == "..") return false;
                if (segment.EndsWith(" ", StringComparison.Ordinal) || segment.EndsWith(".", StringComparison.Ordinal)) return false;
                if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
                string device = segment;
                int dot = device.IndexOf('.');
                if (dot >= 0) device = device.Substring(0, dot);
                device = device.TrimEnd(' ').ToUpperInvariant();
                if (device == "CON" || device == "PRN" || device == "AUX" || device == "NUL") return false;
                if (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal)))
                {
                    char digit = device[3];
                    if (digit >= '1' && digit <= '9') return false;
                }
                return true;
            }

            private static void TryDeleteFile(string path)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }

            private static void ClearReadOnly(string path)
            {
                try
                {
                    FileAttributes attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                    }
                }
                catch
                {
                }
            }

            private bool RequirePrivateData()
            {
                if (_certificate != null && !_protPrivate)
                {
                    Send("536 Data protection required. Send PROT P first.");
                    return false;
                }
                return true;
            }

            private Stream OpenDataStream(TcpClient data)
            {
                Stream stream = data.GetStream();
                if (_certificate == null) return stream;
                // PROT P is enforced before data commands; authenticate the data channel
                // with the same self-signed certificate as the control channel.
                SslStream ssl = new SslStream(stream, false);
                ssl.AuthenticateAsServer(_certificate, false, SslProtocols.Tls12, false);
                return ssl;
            }

            private bool UpgradeControlToTls()
            {
                // AUTH TLS exchanges its reply in plaintext, then the channel is wrapped
                // before any further commands (including credentials) are read.
                SslStream ssl = null;
                try
                {
                    try { if (_reader != null) _reader.Dispose(); } catch { }
                    try { if (_writer != null) _writer.Dispose(); } catch { }
                    _reader = null;
                    _writer = null;
                    _control.ReceiveTimeout = 30000;
                    ssl = new SslStream(_controlStream, false);
                    ssl.AuthenticateAsServer(_certificate, false, SslProtocols.Tls12, false);
                    _controlSsl = ssl;
                    _control.ReceiveTimeout = 600000;
                    _reader = new StreamReader(ssl, new UTF8Encoding(false), false, 4096, true);
                    _writer = new StreamWriter(ssl, new UTF8Encoding(false), 4096, true);
                    _writer.NewLine = "\r\n";
                    _writer.AutoFlush = true;
                    _tlsActive = true;
                    return true;
                }
                catch
                {
                    if (ssl != null)
                    {
                        try { ssl.Dispose(); } catch { }
                    }
                    _tlsActive = false;
                    Close();
                    return false;
                }
            }

            private void Send(string line)
            {
                if (_closed || _writer == null) return;
                try
                {
                    _writer.WriteLine(line);
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                catch (SocketException) { }
            }
        }
    }

    /// <summary>
    /// Finds usable IPv4 addresses to display in the Serve window.
    /// </summary>
    public static class FtpServerNetwork
    {
        private sealed class Candidate
        {
            public string Address;
            public int Score;
            public int Order;
        }

        public static List<string> GetLocalIPv4Addresses()
        {
            List<Candidate> candidates = new List<Candidate>();
            try
            {
                NetworkInterface[] adapters = NetworkInterface.GetAllNetworkInterfaces();
                int order = 0;
                for (int a = 0; a < adapters.Length; a++)
                {
                    NetworkInterface adapter = adapters[a];
                    if (adapter.OperationalStatus != OperationalStatus.Up) continue;
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback
                        || adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    int score = 0;
                    string description = (adapter.Description ?? "").ToLowerInvariant();
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                        || adapter.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet
                        || adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 2;
                    if (description.IndexOf("virtual", StringComparison.Ordinal) >= 0
                        || description.IndexOf("vmware", StringComparison.Ordinal) >= 0
                        || description.IndexOf("hyper-v", StringComparison.Ordinal) >= 0
                        || description.IndexOf("vpn", StringComparison.Ordinal) >= 0
                        || description.IndexOf("tap", StringComparison.Ordinal) >= 0
                        || description.IndexOf("tun", StringComparison.Ordinal) >= 0
                        || description.IndexOf("loopback", StringComparison.Ordinal) >= 0) score -= 3;
                    IPInterfaceProperties properties = null;
                    try { properties = adapter.GetIPProperties(); } catch { }
                    if (properties != null)
                    {
                        try
                        {
                            GatewayIPAddressInformationCollection gateways = properties.GatewayAddresses;
                            for (int g = 0; g < gateways.Count; g++)
                            {
                                if (gateways[g].Address.AddressFamily == AddressFamily.InterNetwork
                                    && !IPAddress.Any.Equals(gateways[g].Address))
                                {
                                    score += 4;
                                    break;
                                }
                            }
                        }
                        catch { }
                        try
                        {
                            UnicastIPAddressInformationCollection addresses = properties.UnicastAddresses;
                            for (int i = 0; i < addresses.Count; i++)
                            {
                                IPAddress address = addresses[i].Address;
                                if (address.AddressFamily != AddressFamily.InterNetwork) continue;
                                if (IPAddress.IsLoopback(address)) continue;
                                string text = address.ToString();
                                if (text.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                                Candidate candidate = new Candidate();
                                candidate.Address = text;
                                candidate.Score = score;
                                candidate.Order = order++;
                                candidates.Add(candidate);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch
            {
            }
            candidates.Sort(delegate(Candidate x, Candidate y)
            {
                int byScore = y.Score.CompareTo(x.Score);
                if (byScore != 0) return byScore;
                return x.Order.CompareTo(y.Order);
            });
            List<string> result = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!result.Contains(candidates[i].Address)) result.Add(candidates[i].Address);
            }
            return result;
        }
    }
}
