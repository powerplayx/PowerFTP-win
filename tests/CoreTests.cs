using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace PowerFTP.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main(string[] args)
        {
            Console.WriteLine("PowerFTP core tests");
            Run("listing parser", TestListingParser);
            Run("file extensions", TestFileExtensions);
            Run("hidden file rules", TestHiddenFileRules);
            Run("remote paths", TestRemotePaths);
            Run("receiver QR link", TestReceiverLink);
            Run("site storage and DPAPI", TestSiteStorage);
            Run("settings storage", TestSettingsStorage);
            Run("export without passwords", TestExportWithoutPasswords);
            Run("export with passwords", TestExportWithPasswords);
            Run("import validation", TestImportValidation);
            Run("unique names", TestUniqueNames);
            Run("local name sanitizing", TestSanitizeNames);
            Run("local file copy", TestLocalFileCopy);
            Run("local file deletion", TestLocalFileDeletion);
            Run("queue batch counters", TestQueueBatchCounters);
            Run("queue parallel transfers", TestQueueConcurrency);
            Run("transfer progress text", TestTransferProgressText);
            Run("built-in FTP server", TestBuiltInFtpServer);
            Run("built-in FTPS server", TestBuiltInFtpsServer);
            Run("FTP server protocol guard", TestFtpServerProtocolGuard);

            if (args.Length >= 5 && string.Equals(args[0], "ftp", StringComparison.OrdinalIgnoreCase))
            {
                int port;
                if (!int.TryParse(args[2], out port))
                {
                    Console.WriteLine("Invalid FTP port.");
                    _failed++;
                }
                else
                {
                    string host = args[1];
                    string user = args[3];
                    string pass = args[4];
                    bool useTls = args.Length >= 6 && string.Equals(args[5], "tls", StringComparison.OrdinalIgnoreCase);
                    Run(useTls ? "FTPS integration" : "FTP integration", delegate { TestFtpIntegration(host, port, user, pass, useTls); });
                }
            }
            else
            {
                Console.WriteLine("[SKIP] FTP integration (pass: ftp <host> <port> <user> <password>)");
            }

            Console.WriteLine();
            Console.WriteLine("PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (SkipTestException ex)
            {
                Console.WriteLine("[SKIP] " + name + ": " + ex.Message);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private sealed class SkipTestException : Exception
        {
            public SkipTestException(string message) : base(message) { }
        }

        private static void Equal<T>(T expected, T actual, string label)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception(label + ": expected [" + expected + "] but got [" + actual + "]");
            }
        }

        private static void TestListingParser()
        {
            string listing =
                "total 24\r\n" +
                "-rw-r--r--    1 ftp      ftp          1234 Jan 02 12:34 readme.txt\r\n" +
                "drwxr-xr-x    2 ftp      ftp          4096 Dec 14 17:50 My Folder\r\n" +
                "lrwxrwxrwx    1 ftp      ftp             7 Jan 01  2024 latest -> releases/2024\r\n" +
                "-rw-r--r-- 1 1000 1000 4321 Jan 02 2024 file with spaces.txt\r\n" +
                "01-02-24  03:04PM       <DIR>          Docs\r\n" +
                "01-02-2024  03:04PM              9876 report.pdf\r\n" +
                "-rw-r--r--    1 ftp      ftp          2048 Jan 02 12:34 .env\r\n" +
                "garbage line that should be ignored\r\n";

            List<FileEntry> entries = ListingParser.Parse(listing);
            Equal(7, entries.Count, "entry count");
            Equal("readme.txt", entries[0].Name, "unix file name");
            Equal(false, entries[0].IsDirectory, "unix file is not directory");
            Equal(1234L, entries[0].Size, "unix file size");
            Equal(12, entries[0].Modified.Hour, "unix time hour");
            Equal(34, entries[0].Modified.Minute, "unix time minute");
            Equal("-rw-r--r--", entries[0].Permission, "unix permission");
            Equal("ftp", entries[0].Owner, "unix owner");
            Equal("My Folder", entries[1].Name, "folder with space");
            Equal(true, entries[1].IsDirectory, "folder is directory");
            Equal("drwxr-xr-x", entries[1].Permission, "unix directory permission");
            Equal("latest", entries[2].Name, "symlink target stripped");
            Equal(2024, entries[2].Modified.Year, "symlink year");
            Equal("file with spaces.txt", entries[3].Name, "fallback parser without group");
            Equal(4321L, entries[3].Size, "fallback size");
            Equal("Docs", entries[4].Name, "DOS directory name");
            Equal(true, entries[4].IsDirectory, "DOS directory flag");
            Equal("report.pdf", entries[5].Name, "DOS file name");
            Equal(9876L, entries[5].Size, "DOS file size");
            Equal(15, entries[5].Modified.Hour, "DOS PM time");
            Equal("", entries[5].Permission, "DOS permission unavailable");
            Equal("", entries[5].Owner, "DOS owner unavailable");
            Equal(".env", entries[6].Name, "hidden dot file name");
            Equal(true, entries[6].IsHidden, "hidden dot file flag");
            Equal(false, entries[0].IsHidden, "normal file is not hidden");

            Equal(0, ListingParser.Parse("").Count, "empty listing");
            Equal(0, ListingParser.Parse("total 0\r\n").Count, "total-only listing");

            string mlsd =
                "type=file;size=1234;modify=20240102123456; readme.txt\r\n" +
                "type=dir;size=0;modify=20240102123456; My Folder\r\n" +
                "type=cdir;modify=20240102123456; .\r\n" +
                "type=pdir;modify=20240102123456; ..\r\n" +
                "type=file;size=2048;modify=20240102123456; .env\r\n" +
                "type=OS.unix=slink;size=7;modify=20240102123456; latest\r\n" +
                "not an mlsd line\r\n";
            List<FileEntry> mlsdEntries = ListingParser.ParseMlsd(mlsd);
            Equal(4, mlsdEntries.Count, "mlsd entry count");
            Equal("readme.txt", mlsdEntries[0].Name, "mlsd file name");
            Equal(false, mlsdEntries[0].IsDirectory, "mlsd file is not directory");
            Equal(1234L, mlsdEntries[0].Size, "mlsd file size");
            Equal(2024, mlsdEntries[0].Modified.Year, "mlsd modified year");
            Equal("My Folder", mlsdEntries[1].Name, "mlsd folder with space");
            Equal(true, mlsdEntries[1].IsDirectory, "mlsd folder is directory");
            Equal(".env", mlsdEntries[2].Name, "mlsd hidden file");
            Equal(true, mlsdEntries[2].IsHidden, "mlsd hidden flag");
            Equal("latest", mlsdEntries[3].Name, "mlsd symlink name");
            Equal(false, mlsdEntries[3].IsDirectory, "mlsd symlink is not directory");
            Equal(0, ListingParser.ParseMlsd("").Count, "empty mlsd listing");

            FileEntry acl = ListingParser.TryParseLine("-rw-r--r--+ 1 alice staff 42 Jan 02 12:34 acl.txt");
            Assert(acl != null, "ACL listing should parse");
            Equal("-rw-r--r--+", acl.Permission, "ACL suffix in permission");
            Equal("alice", acl.Owner, "ACL owner");

            FileEntry noGroup = ListingParser.TryParseLine("-rwxr-xr-x 1 bob 1234 Jan 02 12:34 run.sh");
            Assert(noGroup != null, "listing without group should parse");
            Equal("-rwxr-xr-x", noGroup.Permission, "owner-only permission");
            Equal("bob", noGroup.Owner, "owner-only owner");
        }

        private static void TestFileExtensions()
        {
            Equal("txt", FileEntry.ExtractExtension("report.txt"), "simple extension");
            Equal("gz", FileEntry.ExtractExtension("archive.tar.gz"), "last extension");
            Equal("TXT", FileEntry.ExtractExtension("DATA.TXT"), "extension case preserved");
            Equal("", FileEntry.ExtractExtension("README"), "file without extension");
            Equal("", FileEntry.ExtractExtension(".gitignore"), "leading dot is not an extension");
            Equal("", FileEntry.ExtractExtension("folder."), "trailing dot is not an extension");
            Equal("", FileEntry.ExtractExtension(".."), "dot-only name");
            Equal("b", FileEntry.ExtractExtension("file..b"), "empty middle segment");
            Equal("pdf", FileEntry.ExtractExtension("report .pdf "), "extension with trailing space");

            FileEntry file = new FileEntry();
            file.Name = "report.pdf";
            Equal("pdf", file.FileExtension, "file entry extension");

            FileEntry directory = new FileEntry();
            directory.Name = "folder.v1";
            directory.IsDirectory = true;
            Equal("", directory.FileExtension, "directory has no file extension");
        }

        private static void TestHiddenFileRules()
        {
            Equal(true, FileEntry.IsLocalHidden(".env", FileAttributes.Normal), "dotfile is hidden");
            Equal(true, FileEntry.IsLocalHidden("secret.txt", FileAttributes.Hidden), "hidden attribute");
            Equal(true, FileEntry.IsLocalHidden("system.dat", FileAttributes.System), "system attribute");
            Equal(false, FileEntry.IsLocalHidden("normal.txt", FileAttributes.Normal), "normal file is visible");
            Equal(false, FileEntry.IsLocalHidden("", FileAttributes.Normal), "empty name is visible");
        }

        private static void TestRemotePaths()
        {
            Equal("/", FtpClientService.NormalizeRemoteDirectory(""), "blank dir");
            Equal("/", FtpClientService.NormalizeRemoteDirectory("/../../"), "parent above root");
            Equal("/a/b/", FtpClientService.NormalizeRemoteDirectory("\\a\\.\\c\\..\\b"), "normalized directory");
            Equal("/a/b/c.txt", FtpClientService.NormalizeRemoteFile("/a/b/../b/c.txt"), "normalized file");
            Equal("/a/file name.txt", FtpClientService.CombineRemotePath("/a/", "file name.txt"), "combine with space");
            Equal("/a/sub/", FtpClientService.CombineRemoteDirectory("/a/", "sub"), "combine directory");
            Equal("/a/", FtpClientService.GetParentRemoteDirectory("/a/b/"), "parent of nested dir");
            Equal("/", FtpClientService.GetParentRemoteDirectory("/a/"), "parent of top-level dir");
            Equal("/", FtpClientService.GetParentRemoteDirectory("/"), "parent of root");
            bool threw = false;
            try { FtpClientService.CombineRemotePath("/", "bad/name"); } catch (ArgumentException) { threw = true; }
            Assert(threw, "slash in item name should be rejected");
        }

        private static void TestSiteStorage()
        {
            string dir = Path.Combine(Path.GetTempPath(), "powerftp-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Storage storage = new Storage(dir);
                SiteProfile site = new SiteProfile();
                site.Id = "id-1";
                site.Name = "Test site";
                site.Host = "ftp.example.com";
                site.Port = 2121;
                site.Protocol = "ftps";
                site.Username = "alice";
                site.Password = "s3cr3t-password";
                site.RemotePath = "/public/";
                site.LocalPath = "C:\\Temp";
                site.PassiveMode = false;
                site.TrustInvalidCertificate = true;

                storage.SaveSites(new List<SiteProfile> { site });
                string raw = File.ReadAllText(storage.SitesFilePath);
                Assert(raw.IndexOf("s3cr3t-password", StringComparison.Ordinal) < 0, "plaintext password found on disk");
                Assert(raw.IndexOf("PasswordProtected", StringComparison.Ordinal) >= 0, "encrypted field missing");

                List<SiteProfile> loaded = storage.LoadSites();
                Equal(1, loaded.Count, "loaded site count");
                SiteProfile copy = loaded[0];
                Equal(site.Id, copy.Id, "id");
                Equal(site.Name, copy.Name, "name");
                Equal(site.Host, copy.Host, "host");
                Equal(site.Port, copy.Port, "port");
                Equal(site.Protocol, copy.Protocol, "protocol");
                Equal(site.Password, copy.Password, "decrypted password");
                Equal(site.RemotePath, copy.RemotePath, "remote path");
                Equal(site.LocalPath, copy.LocalPath, "local path");
                Equal(site.PassiveMode, copy.PassiveMode, "passive");
                Equal(site.TrustInvalidCertificate, copy.TrustInvalidCertificate, "trust flag");
                Assert(storage.LastError == "", "storage error: " + storage.LastError);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestReceiverLink()
        {
            ReceiverInvite invite = new ReceiverInvite();
            invite.Host = "192.168.1.20";
            invite.Port = 2121;
            invite.UseTls = true;
            invite.Username = "receiver";
            invite.Password = "secret";
            invite.TrustInvalidCertificate = true;
            Equal("powerftp://receiver?v=1&host=192.168.1.20&port=2121&tls=1&user=receiver&pass=secret&path=%2F&passive=1&trust=1",
                ReceiverLink.Encode(invite), "receiver link default fields");

            invite.UseTls = false;
            invite.Username = "user+name";
            invite.Password = "p@ss word&1";
            invite.RemotePath = "/inbox";
            invite.PassiveMode = false;
            invite.TrustInvalidCertificate = false;
            Equal("powerftp://receiver?v=1&host=192.168.1.20&port=2121&tls=0&user=user%2Bname&pass=p%40ss%20word%261&path=%2Finbox&passive=0&trust=0",
                ReceiverLink.Encode(invite), "receiver link URL encoding");
        }

        private static void TestSettingsStorage()
        {
            string dir = Path.Combine(Path.GetTempPath(), "powerftp-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Storage storage = new Storage(dir);
                AppSettings settings = new AppSettings();
                settings.Theme = "blue";
                settings.LastSiteId = "abc";
                settings.LocalPath = "C:\\Work";
                settings.WindowWidth = 1200;
                settings.WindowHeight = 760;
                settings.Maximized = true;
                settings.ShowRemotePane = false;
                settings.PaneMode = PaneModes.Local;
                settings.ShowHiddenFiles = true;
                settings.ZoomPercent = 125;
                settings.ServeRoot = "C:\\Inbox";
                settings.ServeUsername = "receiver";
                settings.ServePassword = "server-secret";
                settings.ServePort = 2121;
                settings.ServeUseTls = false;
                storage.SaveSettings(settings);
                AppSettings loaded = storage.LoadSettings();
                Equal("blue", loaded.Theme, "theme");
                Equal("abc", loaded.LastSiteId, "last site");
                Equal("C:\\Work", loaded.LocalPath, "local path");
                Equal(1200, loaded.WindowWidth, "width");
                Equal(760, loaded.WindowHeight, "height");
                Equal(true, loaded.Maximized, "maximized");
                Equal(false, loaded.ShowRemotePane, "remote pane visibility");
                Equal("local", loaded.PaneMode, "pane mode");
                Equal(true, loaded.ShowHiddenFiles, "hidden files visibility");
                Equal(125, loaded.ZoomPercent, "app zoom");
                Equal("C:\\Inbox", loaded.ServeRoot, "serve root");
                Equal("receiver", loaded.ServeUsername, "serve username");
                Equal("server-secret", loaded.ServePassword, "serve password");
                Equal(2121, loaded.ServePort, "serve port");
                Equal(false, loaded.ServeUseTls, "serve TLS setting");
                Assert(!File.ReadAllText(storage.SettingsFilePath).Contains("server-secret"), "serve password should be encrypted on disk");
                Assert(storage.LastError == "", "storage error: " + storage.LastError);

                // Older settings files have no ShowRemotePane or Serve fields; the
                // remote pane defaults to visible and the Serve window uses defaults.
                File.WriteAllText(storage.SettingsFilePath,
                    "{\"Theme\":\"dark\",\"LastSiteId\":\"\",\"LocalPath\":\"\",\"WindowWidth\":1400,\"WindowHeight\":840,\"Maximized\":false}");
                AppSettings legacy = storage.LoadSettings();
                Equal(true, legacy.ShowRemotePane, "legacy remote pane visibility default");
                Equal("both", legacy.PaneMode, "legacy pane mode default");
                Equal(false, legacy.ShowHiddenFiles, "legacy hidden files visibility default");
                Equal(100, legacy.ZoomPercent, "legacy app zoom default");
                Equal("", legacy.ServeUsername, "legacy serve username default");
                Equal(2121, legacy.ServePort, "legacy serve port default");
                Equal(true, legacy.ServeUseTls, "legacy serve TLS default");

                File.WriteAllText(storage.SettingsFilePath,
                    "{\"Theme\":\"light\",\"ShowRemotePane\":false}");
                AppSettings legacyLocal = storage.LoadSettings();
                Equal("local", legacyLocal.PaneMode, "legacy local pane mode fallback");
                Equal(false, legacyLocal.ShowRemotePane, "legacy local pane visibility");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static List<SiteProfile> SampleSites()
        {
            SiteProfile a = new SiteProfile();
            a.Id = "a";
            a.Name = "Production";
            a.Host = "prod.example.com";
            a.Username = "deploy";
            a.Password = "prod-secret";
            a.RemotePath = "/var/www/";
            a.Protocol = "ftps";
            SiteProfile b = new SiteProfile();
            b.Id = "b";
            b.Name = "Local test";
            b.Host = "127.0.0.1";
            b.Port = 2121;
            b.Username = "test";
            b.Password = "test-secret";
            return new List<SiteProfile> { a, b };
        }

        private static void TestExportWithoutPasswords()
        {
            Storage storage = new Storage(Path.Combine(Path.GetTempPath(), "powerftp-export-" + Guid.NewGuid().ToString("N")));
            string json = storage.ExportSitesJson(SampleSites(), false);
            Assert(json.IndexOf("PowerFTP-sites", StringComparison.Ordinal) > 0, "format marker missing");
            Assert(json.IndexOf("prod-secret", StringComparison.Ordinal) < 0, "password leaked without opt-in");
            Assert(json.IndexOf("test-secret", StringComparison.Ordinal) < 0, "password leaked without opt-in");
            Assert(json.IndexOf("\"password\"", StringComparison.Ordinal) < 0, "password field present without opt-in");
            Assert(json.IndexOf("prod.example.com", StringComparison.Ordinal) > 0, "host missing");
            int skipped;
            List<SiteProfile> imported = storage.ImportSitesJson(json, out skipped);
            Equal(0, skipped, "skipped count");
            Equal(2, imported.Count, "imported count");
            Equal("", imported[0].Password, "password should be blank");
            Equal("Production", imported[0].Name, "imported name");
            Equal("ftps", imported[0].Protocol, "imported protocol");
            Assert(imported[0].Id != "a", "imported id should be fresh");
        }

        private static void TestExportWithPasswords()
        {
            Storage storage = new Storage(Path.Combine(Path.GetTempPath(), "powerftp-export-" + Guid.NewGuid().ToString("N")));
            string json = storage.ExportSitesJson(SampleSites(), true);
            Assert(json.IndexOf("\"includePasswords\": true", StringComparison.Ordinal) > 0, "include marker missing");
            Assert(json.IndexOf("prod-secret", StringComparison.Ordinal) > 0, "password not exported when requested");
            int skipped;
            List<SiteProfile> imported = storage.ImportSitesJson(json, out skipped);
            Equal(0, skipped, "skipped count");
            Equal("prod-secret", imported[0].Password, "imported password");
            Equal("test-secret", imported[1].Password, "imported password");
            Equal(true, imported[1].PassiveMode, "passive default");
            Equal(21, imported[0].Port, "default port");
        }

        private static void TestImportValidation()
        {
            Storage storage = new Storage(Path.Combine(Path.GetTempPath(), "powerftp-import-" + Guid.NewGuid().ToString("N")));
            int skipped;
            bool threw = false;
            try { storage.ImportSitesJson("not json", out skipped); } catch (InvalidDataException) { threw = true; }
            Assert(threw, "invalid JSON should throw InvalidDataException");

            threw = false;
            try { storage.ImportSitesJson("{\"format\":\"SomethingElse\",\"sites\":[]}", out skipped); } catch (InvalidDataException) { threw = true; }
            Assert(threw, "foreign format should throw");

            string json = "{\"sites\":[{\"host\":\"\",\"name\":\"bad\"},{\"host\":\"good.example.com\",\"port\":99999,\"protocol\":\"weird\"}]}";
            List<SiteProfile> imported = storage.ImportSitesJson(json, out skipped);
            Equal(1, skipped, "skipped invalid site");
            Equal(1, imported.Count, "valid imported site");
            Equal(21, imported[0].Port, "out-of-range port fallback");
            Equal("ftp", imported[0].Protocol, "unknown protocol fallback");
            Equal("good.example.com", imported[0].Name, "fallback name from host");
        }

        private static void TestUniqueNames()
        {
            List<string> existing = new List<string> { "Prod", "Prod (2)" };
            Equal("Prod (3)", Storage.MakeUniqueName("Prod", existing), "next unique name");
            Equal("New", Storage.MakeUniqueName("New", existing), "unused name");
        }

        private static void TestSanitizeNames()
        {
            Equal("report_2024.pdf", FtpClientService.SanitizeLocalFileName("report:2024.pdf"), "invalid char replaced");
            Equal("_CON", FtpClientService.SanitizeLocalFileName("CON"), "reserved name prefixed");
            Equal("trailing", FtpClientService.SanitizeLocalFileName("trailing... "), "trailing dots trimmed");
            Equal("_", FtpClientService.SanitizeLocalFileName(".."), "dot-dot replaced");
            Equal("plain name.txt", FtpClientService.SanitizeLocalFileName("plain name.txt"), "normal name");
        }

        private static void TestLocalFileCopy()
        {
            string root = Path.Combine(Path.GetTempPath(), "powerftp-copy-" + Guid.NewGuid().ToString("N"));
            try
            {
                string sourceDir = Path.Combine(root, "source");
                string targetDir = Path.Combine(root, "target");
                Directory.CreateDirectory(Path.Combine(sourceDir, "folder", "sub"));
                Directory.CreateDirectory(Path.Combine(sourceDir, "folder", "empty"));
                Directory.CreateDirectory(targetDir);
                File.WriteAllText(Path.Combine(sourceDir, "top.txt"), "top");
                File.WriteAllText(Path.Combine(sourceDir, "folder", "a.txt"), "alpha");
                File.WriteAllText(Path.Combine(sourceDir, "folder", "sub", "b.txt"), "beta");

                string topSource = Path.Combine(sourceDir, "top.txt");
                string topTarget = Path.Combine(targetDir, "top.txt");
                LocalFileCopy.CopyPath(topSource, topTarget);
                Equal("top", File.ReadAllText(topTarget), "copied file content");
                Assert(File.Exists(topSource), "copy must leave the source in place");

                LocalFileCopy.CopyPath(Path.Combine(sourceDir, "folder"), Path.Combine(targetDir, "folder"));
                Equal("alpha", File.ReadAllText(Path.Combine(targetDir, "folder", "a.txt")), "nested file copy");
                Equal("beta", File.ReadAllText(Path.Combine(targetDir, "folder", "sub", "b.txt")), "deep nested file copy");
                Assert(Directory.Exists(Path.Combine(targetDir, "folder", "empty")), "empty folder should be copied");

                File.SetAttributes(topTarget, FileAttributes.ReadOnly);
                LocalFileCopy.CopyPath(topSource, topTarget);
                Equal("top", File.ReadAllText(topTarget), "read-only destination overwritten");
                File.SetAttributes(topTarget, FileAttributes.Normal);

                string folderSource = Path.Combine(sourceDir, "folder");
                bool threw = false;
                try { LocalFileCopy.CopyPath(topSource, topSource); } catch (IOException) { threw = true; }
                Assert(threw, "copying a file onto itself should throw");

                threw = false;
                try { LocalFileCopy.CopyPath(folderSource, Path.Combine(folderSource, "copy")); } catch (IOException) { threw = true; }
                Assert(threw, "copying a folder into itself should throw");

                threw = false;
                try { LocalFileCopy.CopyPath(folderSource, topSource); } catch (IOException) { threw = true; }
                Assert(threw, "copying a folder over a file should throw");

                Assert(LocalFileCopy.IsSamePath(topSource, Path.Combine(sourceDir, ".", "top.txt")), "same-path helper");
                Assert(LocalFileCopy.IsSameOrInside(Path.Combine(folderSource, "sub", "b.txt"), folderSource), "inside helper");
                Assert(!LocalFileCopy.IsSameOrInside(topSource, folderSource), "unrelated path helper");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private static void TestLocalFileDeletion()
        {
            string root = Path.Combine(Path.GetTempPath(), "powerftp-delete-" + Guid.NewGuid().ToString("N"));
            string tree = Path.Combine(root, "tree");
            string locked = Path.Combine(root, "locked");
            string lockedFile = Path.Combine(locked, "a-locked.txt");
            try
            {
                Directory.CreateDirectory(Path.Combine(tree, "readonly", "sub"));
                File.WriteAllText(Path.Combine(tree, "readonly", "sub", "a.txt"), "alpha");
                File.WriteAllText(Path.Combine(tree, "readonly", "b.txt"), "beta");
                File.WriteAllText(Path.Combine(tree, "top.txt"), "top");
                File.SetAttributes(Path.Combine(tree, "readonly", "sub", "a.txt"), FileAttributes.ReadOnly);
                File.SetAttributes(Path.Combine(tree, "readonly"), FileAttributes.ReadOnly);
                File.SetAttributes(tree, FileAttributes.ReadOnly);

                List<string> failures = LocalFileDeletion.DeletePaths(new string[] { tree });
                Equal(0, failures.Count, "read-only tree deletion failures");
                Assert(!Directory.Exists(tree), "read-only tree should be deleted");

                Directory.CreateDirectory(locked);
                File.WriteAllText(lockedFile, "locked");
                File.WriteAllText(Path.Combine(locked, "m-middle.txt"), "middle");
                File.WriteAllText(Path.Combine(locked, "z-other.txt"), "other");
                using (FileStream hold = new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    failures = LocalFileDeletion.DeletePaths(new string[] { locked });
                    Assert(failures.Count > 0, "locked file should be reported");
                    Assert(failures.Any(f => f.IndexOf("a-locked.txt", StringComparison.Ordinal) >= 0), "locked file path should be reported");
                    Assert(!File.Exists(Path.Combine(locked, "m-middle.txt")), "middle siblings should still be deleted");
                    Assert(!File.Exists(Path.Combine(locked, "z-other.txt")), "later siblings should still be deleted");
                    Assert(File.Exists(lockedFile), "locked file should remain");
                }

                failures = LocalFileDeletion.DeletePaths(new string[] { locked });
                Equal(0, failures.Count, "locked tree retry failures");
                Assert(!Directory.Exists(locked), "locked tree should be deleted after release");
            }
            finally
            {
                try
                {
                    LocalFileDeletion.DeletePaths(new string[] { tree, locked });
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                }
                catch
                {
                }
            }
        }

        private static void TestQueueBatchCounters()
        {
            string dir = Path.Combine(Path.GetTempPath(), "powerftp-queue-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                using (ManualResetEventSlim gate = new ManualResetEventSlim(false))
                {
                    // Hold the workers at the client-provider gate until both jobs are queued.
                    // Otherwise a fast worker can finish the first job and start a second batch
                    // between the two Enqueue calls.
                    TransferQueue queue = new TransferQueue(delegate { gate.Wait(); return null; });
                    File.WriteAllText(Path.Combine(dir, "a.bin"), "abc");
                    queue.Enqueue(TransferKind.UploadFile, Path.Combine(dir, "a.bin"), "/a.bin", "a.bin", 3);
                    queue.Enqueue(TransferKind.UploadFile, Path.Combine(dir, "missing.bin"), "/missing.bin", "missing.bin", 0);
                    gate.Set();
                    WaitUntilIdle(queue, 10);
                    Equal(0, queue.CompletedInBatch, "completed batch count without a client");
                    Equal(2, queue.FailedInBatch, "failed batch count without a client");
                    List<TransferJob> jobs = queue.GetSnapshot();
                    Equal(TransferStatus.Failed, jobs[1].Status, "missing file status");
                    Assert(jobs[1].Error.Length > 0, "missing file error should be populated");
                    int retried = queue.RetryFailed();
                    Equal(2, retried, "retried count");
                    WaitUntilIdle(queue, 10);
                    Equal(0, queue.CompletedInBatch, "completed after retry without a client");
                    Equal(2, queue.FailedInBatch, "failed after retry without a client");
                    queue.ClearFinished();
                    Equal(0, queue.GetSnapshot().Count, "cleared count");
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void WaitUntilIdle(TransferQueue queue, int seconds)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < deadline)
            {
                if (!queue.IsBusy) return;
                Thread.Sleep(25);
            }
            throw new Exception("Queue did not become idle within " + seconds + " seconds.");
        }

        private static void TestQueueConcurrency()
        {
            using (ManualResetEventSlim bothStarted = new ManualResetEventSlim(false))
            {
                int entered = 0;
                TransferQueue queue = new TransferQueue(delegate
                {
                    if (Interlocked.Increment(ref entered) == 2) bothStarted.Set();
                    bothStarted.Wait(5000);
                    return null;
                });
                queue.Enqueue(TransferKind.UploadFile, "a.bin", "/a.bin", "a.bin", 1);
                queue.Enqueue(TransferKind.UploadFile, "b.bin", "/b.bin", "b.bin", 1);
                bool ranInParallel = bothStarted.Wait(5000);
                WaitUntilIdle(queue, 15);
                Assert(ranInParallel, "two queued jobs should enter the client provider concurrently");
                Equal(2, queue.FailedInBatch, "parallel failed count");
            }
        }

        private static void TestTransferProgressText()
        {
            TransferJob download = new TransferJob();
            download.Kind = TransferKind.DownloadDirectory;
            download.DisplayName = "Design assets/";
            download.FilesDone = 7;
            download.FilesTotal = 24;
            download.CurrentItem = "photo.png";
            Equal("Downloading Design assets/ (7/24) - photo.png", download.DescribeDirectoryProgress(), "download folder progress text");

            TransferJob upload = new TransferJob();
            upload.Kind = TransferKind.UploadDirectory;
            upload.DisplayName = "Reports/";
            upload.FilesDone = 0;
            upload.FilesTotal = 3;
            Equal("Uploading Reports/ (0/3)", upload.DescribeDirectoryProgress(), "upload folder progress text");
        }

        private static void TestFtpIntegration(string host, int port, string user, string password, bool useTls)
        {
            string work = Path.Combine(Path.GetTempPath(), "powerftp-ftp-" + Guid.NewGuid().ToString("N"));
            string local = Path.Combine(work, "local");
            Directory.CreateDirectory(local);

            SiteProfile site = new SiteProfile();
            site.Id = "integration";
            site.Name = "Mock FTP";
            site.Host = host;
            site.Port = port;
            site.Username = user;
            site.Password = password;
            site.RemotePath = "/";
            site.Protocol = useTls ? "ftps" : "ftp";
            site.TrustInvalidCertificate = useTls;

            try
            {
                using (FtpClientService service = new FtpClientService(site))
                {
                    List<FileEntry> root = service.Connect(CancellationToken.None);
                    Assert(root.Any(e => e.Name == "readme.txt" && !e.IsDirectory), "root listing should contain readme.txt");
                    Assert(root.Any(e => e.Name == "incoming" && e.IsDirectory), "root listing should contain incoming directory");

                    string uploadPath = Path.Combine(local, "uploaded.txt");
                    File.WriteAllText(uploadPath, "uploaded content\n");
                    long uploadedBytes = 0;
                    int uploadProgressCalls = 0;
                    service.UploadFile(uploadPath, "/uploaded.txt", delegate(long count)
                    {
                        uploadedBytes += count;
                        uploadProgressCalls++;
                    }, CancellationToken.None);
                    Equal(17L, uploadedBytes, "upload progress total");
                    Assert(uploadProgressCalls > 0, "upload progress callback");
                    List<FileEntry> afterUpload = service.ListDirectory("/", CancellationToken.None);
                    Assert(afterUpload.Any(e => e.Name == "uploaded.txt" && e.Size == 17), "uploaded file missing or wrong size");

                    string downloadPath = Path.Combine(local, "readme-download.txt");
                    long downloadedBytes = 0;
                    int downloadProgressCalls = 0;
                    service.DownloadFile("/readme.txt", downloadPath, delegate(long count)
                    {
                        downloadedBytes += count;
                        downloadProgressCalls++;
                    }, CancellationToken.None);
                    Equal(18L, downloadedBytes, "download progress total");
                    Assert(downloadProgressCalls > 0, "download progress callback");
                    Equal("hello from server\n", File.ReadAllText(downloadPath), "downloaded content");

                    service.MakeDirectory("/newdir", CancellationToken.None);
                    Assert(service.ListDirectory("/", CancellationToken.None).Any(e => e.Name == "newdir" && e.IsDirectory), "newdir missing");
                    service.Rename("/", "uploaded.txt", "renamed.txt", CancellationToken.None);
                    Assert(!service.ListDirectory("/", CancellationToken.None).Any(e => e.Name == "uploaded.txt"), "old name still present");
                    Assert(service.ListDirectory("/", CancellationToken.None).Any(e => e.Name == "renamed.txt"), "new name missing");

                    // Build a local tree to upload, including nested folders.
                    Directory.CreateDirectory(Path.Combine(local, "tree", "sub"));
                    File.WriteAllText(Path.Combine(local, "tree", "one.txt"), "one");
                    File.WriteAllText(Path.Combine(local, "tree", "sub", "two.txt"), "two-two");
                    File.WriteAllText(Path.Combine(local, "tree", "empty.bin"), "");

                    service.EnsureRemoteDirectory("/newdir/tree/", CancellationToken.None);
                    service.UploadDirectory(Path.Combine(local, "tree"), "/newdir/tree/", null, null, CancellationToken.None);
                    List<FileEntry> treeListing = service.ListDirectory("/newdir/tree/", CancellationToken.None);
                    Assert(treeListing.Any(e => e.Name == "one.txt"), "uploaded tree file missing");
                    Assert(treeListing.Any(e => e.Name == "sub" && e.IsDirectory), "uploaded tree folder missing");

                    string downloadDir = Path.Combine(local, "downloaded-tree");
                    service.DownloadDirectory("/newdir/tree/", downloadDir, null, null, CancellationToken.None);
                    Equal("one", File.ReadAllText(Path.Combine(downloadDir, "one.txt")), "downloaded tree file");
                    Equal("two-two", File.ReadAllText(Path.Combine(downloadDir, "sub", "two.txt")), "downloaded nested file");

                    // Transfer queue uses the same service.
                    TransferQueue queue = new TransferQueue(delegate { return service; });
                    string queuedLocal = Path.Combine(local, "queued.bin");
                    File.WriteAllText(queuedLocal, "queue data");
                    queue.Enqueue(TransferKind.UploadFile, queuedLocal, "/queued.bin", "queued.bin", 10);
                    string queuedDownload = Path.Combine(local, "queued-download.bin");
                    queue.Enqueue(TransferKind.DownloadFile, queuedDownload, "/readme.txt", "readme.txt", 0);
                    WaitUntilIdle(queue, 20);
                    Equal(2, queue.CompletedInBatch, "queue completed count");
                    Equal(0, queue.FailedInBatch, "queue failed count");
                    Equal("hello from server\n", File.ReadAllText(queuedDownload), "queued download content");
                    queue.ClearFinished();

                    service.DeleteFile("/renamed.txt", CancellationToken.None);
                    service.DeleteRemoteDirectoryRecursive("/newdir/tree/", null, CancellationToken.None);
                    service.RemoveDirectory("/newdir/", CancellationToken.None);
                    List<FileEntry> finalRoot = service.ListDirectory("/", CancellationToken.None);
                    Assert(!finalRoot.Any(e => e.Name == "newdir"), "newdir should be deleted");
                    Assert(!finalRoot.Any(e => e.Name == "renamed.txt"), "renamed.txt should be deleted");
                    Assert(finalRoot.Any(e => e.Name == "queued.bin"), "queued.bin should remain");
                }
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        private static void TestBuiltInFtpServer()
        {
            string work = Path.Combine(Path.GetTempPath(), "powerftp-serve-" + Guid.NewGuid().ToString("N"));
            string root = Path.Combine(work, "root");
            string local = Path.Combine(work, "local");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(local);
            File.WriteAllText(Path.Combine(root, "welcome.txt"), "welcome");
            int port = FindFreePort();
            int received = 0;
            string lastReceived = "";
            ManualResetEventSlim uploaded = new ManualResetEventSlim(false);
            try
            {
                using (LightFtpServer server = new LightFtpServer())
                {
                    server.FileReceived += delegate(string path)
                    {
                        lastReceived = path;
                        Interlocked.Increment(ref received);
                        uploaded.Set();
                    };
                    server.Start(root, "tester", "s3cret", port);
                    Assert(server.IsRunning, "server should be running");
                    Assert(server.Port == port, "server should report the listening port");

                    SiteProfile site = new SiteProfile();
                    site.Id = "built-in";
                    site.Name = "Built-in FTP";
                    site.Host = "127.0.0.1";
                    site.Port = port;
                    site.Username = "tester";
                    site.Password = "s3cret";
                    site.RemotePath = "/";
                    site.PassiveMode = true;

                    using (FtpClientService service = new FtpClientService(site))
                    {
                        List<FileEntry> initial = service.Connect(CancellationToken.None);
                        Assert(initial.Any(e => e.Name == "welcome.txt" && !e.IsDirectory), "initial listing should contain welcome.txt");

                        string uploadPath = Path.Combine(local, "received file.txt");
                        File.WriteAllText(uploadPath, "first upload");
                        service.UploadFile(uploadPath, "/received file.txt", null, CancellationToken.None);
                        Assert(uploaded.Wait(5000), "server should report the received file");
                        Equal(Path.GetFullPath(Path.Combine(root, "received file.txt")), Path.GetFullPath(lastReceived), "received file path");
                        Equal("first upload", File.ReadAllText(Path.Combine(root, "received file.txt")), "first uploaded content");

                        // Overwriting an existing file should replace it through the same STOR command.
                        File.WriteAllText(uploadPath, "second upload!");
                        service.UploadFile(uploadPath, "/received file.txt", null, CancellationToken.None);
                        Equal("second upload!", File.ReadAllText(Path.Combine(root, "received file.txt")), "overwritten content");
                        Assert(SpinWait.SpinUntil(delegate { return received >= 2; }, 5000), "server should report the overwritten file");

                        List<FileEntry> afterUpload = service.ListDirectory("/", CancellationToken.None);
                        Assert(afterUpload.Any(e => e.Name == "received file.txt" && e.Size == 14), "uploaded file should appear in LIST with its size");

                        string downloadPath = Path.Combine(local, "downloaded.txt");
                        service.DownloadFile("/received file.txt", downloadPath, null, CancellationToken.None);
                        Equal("second upload!", File.ReadAllText(downloadPath), "downloaded content");

                        service.EnsureRemoteDirectory("/Inbox/tree/", CancellationToken.None);
                        string nestedPath = Path.Combine(local, "note.txt");
                        File.WriteAllText(nestedPath, "note");
                        service.UploadFile(nestedPath, "/Inbox/tree/note.txt", null, CancellationToken.None);
                        Assert(File.Exists(Path.Combine(root, "Inbox", "tree", "note.txt")), "nested upload should be stored in the selected folder");

                        service.Rename("/", "received file.txt", "renamed file.txt", CancellationToken.None);
                        Assert(File.Exists(Path.Combine(root, "renamed file.txt")), "renamed file should exist");
                        Assert(!File.Exists(Path.Combine(root, "received file.txt")), "old file name should be gone");

                        service.DeleteFile("/renamed file.txt", CancellationToken.None);
                        service.DeleteFile("/Inbox/tree/note.txt", CancellationToken.None);
                        service.RemoveDirectory("/Inbox/tree/", CancellationToken.None);
                        service.RemoveDirectory("/Inbox/", CancellationToken.None);
                        Assert(!Directory.Exists(Path.Combine(root, "Inbox")), "remote folder should be removable after emptying it");

                        File.WriteAllText(Path.Combine(root, "read-only-file.txt"), "read only");
                        File.SetAttributes(Path.Combine(root, "read-only-file.txt"), FileAttributes.ReadOnly);
                        service.DeleteFile("/read-only-file.txt", CancellationToken.None);
                        Assert(!File.Exists(Path.Combine(root, "read-only-file.txt")), "read-only remote file should be deleted");

                        string readOnlyTree = Path.Combine(root, "ReadOnlyTree");
                        Directory.CreateDirectory(Path.Combine(readOnlyTree, "inner"));
                        File.WriteAllText(Path.Combine(readOnlyTree, "inner", "a.txt"), "alpha");
                        File.WriteAllText(Path.Combine(readOnlyTree, "b.txt"), "beta");
                        File.SetAttributes(Path.Combine(readOnlyTree, "inner", "a.txt"), FileAttributes.ReadOnly);
                        File.SetAttributes(Path.Combine(readOnlyTree, "inner"), FileAttributes.ReadOnly);
                        File.SetAttributes(readOnlyTree, FileAttributes.ReadOnly);
                        List<string> readOnlyFailures = service.DeleteRemoteDirectoryRecursive("/ReadOnlyTree", null, CancellationToken.None);
                        Equal(0, readOnlyFailures.Count, "read-only remote tree delete failures");
                        Assert(!Directory.Exists(readOnlyTree), "read-only remote tree should be deleted");

                        string lockedTree = Path.Combine(root, "LockedTree");
                        Directory.CreateDirectory(lockedTree);
                        string lockedRemoteFile = Path.Combine(lockedTree, "a-locked.txt");
                        File.WriteAllText(lockedRemoteFile, "locked");
                        File.WriteAllText(Path.Combine(lockedTree, "m-middle.txt"), "middle");
                        File.WriteAllText(Path.Combine(lockedTree, "z-other.txt"), "other");
                        using (FileStream hold = new FileStream(lockedRemoteFile, FileMode.Open, FileAccess.Read, FileShare.None))
                        {
                            List<string> lockedFailures = service.DeleteRemoteDirectoryRecursive("/LockedTree", null, CancellationToken.None);
                            Assert(lockedFailures.Count > 0, "locked remote file should be reported");
                            Assert(lockedFailures.Any(f => f.IndexOf("a-locked.txt", StringComparison.Ordinal) >= 0), "locked remote path should be reported");
                            Assert(!File.Exists(Path.Combine(lockedTree, "m-middle.txt")), "middle remote files should still be deleted");
                            Assert(!File.Exists(Path.Combine(lockedTree, "z-other.txt")), "later remote files should still be deleted");
                            Assert(File.Exists(lockedRemoteFile), "locked remote file should remain");
                        }
                        List<string> retryLocked = service.DeleteRemoteDirectoryRecursive("/LockedTree", null, CancellationToken.None);
                        Equal(0, retryLocked.Count, "locked remote tree retry failures");
                        Assert(!Directory.Exists(lockedTree), "locked remote tree should be deleted after release");

                        string uploadTree = Path.Combine(local, "multi");
                        Directory.CreateDirectory(Path.Combine(uploadTree, "a"));
                        Directory.CreateDirectory(Path.Combine(uploadTree, "b", "c"));
                        Directory.CreateDirectory(Path.Combine(uploadTree, "empty"));
                        for (int i = 0; i < 5; i++)
                        {
                            File.WriteAllText(Path.Combine(uploadTree, "root" + i + ".txt"), "root-" + i);
                        }
                        File.WriteAllText(Path.Combine(uploadTree, "a", "a1.txt"), "a1");
                        File.WriteAllText(Path.Combine(uploadTree, "a", "a2.txt"), "a2");
                        File.WriteAllText(Path.Combine(uploadTree, "b", "c", "c1.txt"), "c1");
                        object uploadProgressGate = new object();
                        int uploadProgressDone = 0;
                        int uploadProgressTotal = 0;
                        int uploadProgressCalls = 0;
                        service.UploadDirectory(uploadTree, "/MultiTree/", null, null,
                            delegate(int completed, int total)
                            {
                                lock (uploadProgressGate)
                                {
                                    if (completed > uploadProgressDone) uploadProgressDone = completed;
                                    uploadProgressTotal = total;
                                    uploadProgressCalls++;
                                }
                            }, CancellationToken.None);
                        Equal(8, uploadProgressTotal, "upload directory file total");
                        Equal(8, uploadProgressDone, "upload directory files completed");
                        Equal(9, uploadProgressCalls, "upload directory progress callbacks");
                        for (int i = 0; i < 5; i++)
                        {
                            Equal("root-" + i, File.ReadAllText(Path.Combine(root, "MultiTree", "root" + i + ".txt")), "uploaded parallel file " + i);
                        }
                        Assert(Directory.Exists(Path.Combine(root, "MultiTree", "empty")), "uploaded empty folder missing");
                        Equal("c1", File.ReadAllText(Path.Combine(root, "MultiTree", "b", "c", "c1.txt")), "uploaded nested file");

                        string downloadTree = Path.Combine(local, "multi-download");
                        object downloadProgressGate = new object();
                        int downloadProgressDone = 0;
                        int downloadProgressTotal = 0;
                        int downloadProgressCalls = 0;
                        service.DownloadDirectory("/MultiTree/", downloadTree, null, null,
                            delegate(int completed, int total)
                            {
                                lock (downloadProgressGate)
                                {
                                    if (completed > downloadProgressDone) downloadProgressDone = completed;
                                    downloadProgressTotal = total;
                                    downloadProgressCalls++;
                                }
                            }, CancellationToken.None);
                        Equal(8, downloadProgressTotal, "download directory file total");
                        Equal(8, downloadProgressDone, "download directory files completed");
                        Equal(9, downloadProgressCalls, "download directory progress callbacks");
                        for (int i = 0; i < 5; i++)
                        {
                            Equal("root-" + i, File.ReadAllText(Path.Combine(downloadTree, "root" + i + ".txt")), "downloaded parallel file " + i);
                        }
                        Equal("c1", File.ReadAllText(Path.Combine(downloadTree, "b", "c", "c1.txt")), "downloaded nested file");
                        Assert(Directory.Exists(Path.Combine(downloadTree, "empty")), "downloaded empty folder missing");

                        TransferQueue directoryQueue = new TransferQueue(delegate { return service; });
                        string queuedDownloadTree = Path.Combine(local, "queue-multi-download");
                        TransferJob queuedDirectory = directoryQueue.Enqueue(TransferKind.DownloadDirectory,
                            queuedDownloadTree, "/MultiTree/", "MultiTree/", 0);
                        WaitUntilIdle(directoryQueue, 20);
                        TransferJob queuedDirectoryResult = null;
                        List<TransferJob> queuedDirectoryJobs = directoryQueue.GetSnapshot();
                        for (int i = 0; i < queuedDirectoryJobs.Count; i++)
                        {
                            if (queuedDirectoryJobs[i].Id == queuedDirectory.Id) queuedDirectoryResult = queuedDirectoryJobs[i];
                        }
                        Assert(queuedDirectoryResult != null, "queued directory job should remain in the snapshot");
                        Equal(TransferStatus.Completed, queuedDirectoryResult.Status, "queued directory status");
                        Equal(8, queuedDirectoryResult.FilesTotal, "queued directory file total");
                        Equal(8, queuedDirectoryResult.FilesDone, "queued directory files completed");
                        Equal("Downloading MultiTree/ (8/8)", queuedDirectoryResult.DescribeDirectoryProgress(), "queued directory progress text");
                        Assert(File.Exists(Path.Combine(queuedDownloadTree, "b", "c", "c1.txt")), "queued directory nested file missing");

                        Equal(0, service.DeleteRemoteDirectoryRecursive("/MultiTree", null, CancellationToken.None).Count, "multi tree delete failures");
                        Assert(!Directory.Exists(Path.Combine(root, "MultiTree")), "multi tree should be deleted");

                        string hiddenTree = Path.Combine(root, "HiddenTree");
                        Directory.CreateDirectory(Path.Combine(hiddenTree, ".hidden-dir"));
                        File.WriteAllText(Path.Combine(hiddenTree, "visible.txt"), "visible");
                        File.WriteAllText(Path.Combine(hiddenTree, ".htaccess"), "hidden");
                        File.WriteAllText(Path.Combine(hiddenTree, ".hidden-dir", "deep.txt"), "deep");
                        server.HideDotFilesForTest = true;
                        List<FileEntry> normalHidden = service.ListDirectory("/HiddenTree", CancellationToken.None);
                        Equal(1, normalHidden.Count, "hidden listing count without -a");
                        Equal("visible.txt", normalHidden[0].Name, "only the visible file is listed without -a");
                        List<FileEntry> withHidden = service.ListDirectory("/HiddenTree", true, CancellationToken.None);
                        Equal(3, withHidden.Count, "hidden listing count with -a");
                        Assert(withHidden.Any(e => e.Name == ".htaccess" && e.IsHidden && !e.IsDirectory), "hidden dot file should be included and marked");
                        Assert(withHidden.Any(e => e.Name == ".hidden-dir" && e.IsHidden && e.IsDirectory), "hidden dot folder should be included and marked");
                        List<string> hiddenFailures = service.DeleteRemoteDirectoryRecursive("/HiddenTree", null, CancellationToken.None);
                        Equal(0, hiddenFailures.Count, "hidden remote tree delete failures");
                        Assert(!Directory.Exists(hiddenTree), "hidden remote tree should be deleted");

                        string mlsdTree = Path.Combine(root, "MlsdHiddenTree");
                        Directory.CreateDirectory(Path.Combine(mlsdTree, ".hidden-dir"));
                        File.WriteAllText(Path.Combine(mlsdTree, "visible.txt"), "visible");
                        File.WriteAllText(Path.Combine(mlsdTree, ".htaccess"), "hidden");
                        File.WriteAllText(Path.Combine(mlsdTree, ".hidden-dir", "deep.txt"), "deep");
                        server.RejectListAForTest = true;
                        List<FileEntry> mlsdWithHidden = service.ListDirectory("/MlsdHiddenTree", true, CancellationToken.None);
                        Equal(3, mlsdWithHidden.Count, "MLSD fallback hidden listing count");
                        Assert(mlsdWithHidden.Any(e => e.Name == ".htaccess" && e.IsHidden && !e.IsDirectory), "MLSD fallback should include hidden files");
                        Assert(mlsdWithHidden.Any(e => e.Name == ".hidden-dir" && e.IsHidden && e.IsDirectory), "MLSD fallback should include hidden folders");
                        List<string> mlsdFailures = service.DeleteRemoteDirectoryRecursive("/MlsdHiddenTree", null, CancellationToken.None);
                        Equal(0, mlsdFailures.Count, "MLSD fallback hidden tree delete failures");
                        Assert(!Directory.Exists(mlsdTree), "MLSD fallback hidden tree should be deleted");
                        server.RejectListAForTest = false;

                        string strictListTree = Path.Combine(root, "StrictListTree");
                        Directory.CreateDirectory(Path.Combine(strictListTree, ".hidden-dir"));
                        File.WriteAllText(Path.Combine(strictListTree, "visible.txt"), "visible");
                        File.WriteAllText(Path.Combine(strictListTree, ".htaccess"), "hidden");
                        File.WriteAllText(Path.Combine(strictListTree, ".hidden-dir", "deep.txt"), "deep");
                        server.RejectMlsdForTest = true;
                        server.StrictListOptionSyntaxForTest = true;
                        List<FileEntry> strictWithHidden = service.ListDirectory("/StrictListTree", true, CancellationToken.None);
                        Equal(3, strictWithHidden.Count, "strict LIST -a hidden listing count");
                        Assert(strictWithHidden.Any(e => e.Name == ".htaccess" && e.IsHidden && !e.IsDirectory), "strict LIST -a should include hidden files");
                        Assert(strictWithHidden.Any(e => e.Name == ".hidden-dir" && e.IsHidden && e.IsDirectory), "strict LIST -a should include hidden folders");
                        List<string> strictFailures = service.DeleteRemoteDirectoryRecursive("/StrictListTree", null, CancellationToken.None);
                        Equal(0, strictFailures.Count, "strict LIST -a hidden tree delete failures");
                        Assert(!Directory.Exists(strictListTree), "strict LIST -a hidden tree should be deleted");
                        server.StrictListOptionSyntaxForTest = false;
                        server.RejectMlsdForTest = false;
                        server.HideDotFilesForTest = false;
                    }

                    SiteProfile wrong = site.Clone();
                    wrong.Password = "wrong-password";
                    bool rejected = false;
                    using (FtpClientService badClient = new FtpClientService(wrong))
                    {
                        try
                        {
                            badClient.Connect(CancellationToken.None);
                        }
                        catch (FtpClientException)
                        {
                            rejected = true;
                        }
                    }
                    Assert(rejected, "server should reject a wrong password");
                    server.Stop();
                    Assert(!server.IsRunning, "server should stop");
                }
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        private static void TestBuiltInFtpsServer()
        {
            string work = Path.Combine(Path.GetTempPath(), "powerftp-serve-ftps-" + Guid.NewGuid().ToString("N"));
            string root = Path.Combine(work, "root");
            string local = Path.Combine(work, "local");
            string data = Path.Combine(work, "data");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(local);
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(root, "welcome.txt"), "welcome");
            try
            {
                X509Certificate2 certificate;
                try
                {
                    certificate = FtpServerCertificateStore.LoadOrCreate(data);
                }
                catch (CryptographicException ex)
                {
                    if (ex.Message.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        throw new SkipTestException("certificate key storage is unavailable in this environment.");
                    }
                    throw;
                }
                using (X509Certificate2 cached = FtpServerCertificateStore.LoadOrCreate(data))
                {
                    Equal(certificate.Thumbprint, cached.Thumbprint, "FTPS certificate cache thumbprint");
                    Assert(cached.HasPrivateKey, "cached FTPS certificate should keep its private key");
                }

                using (certificate)
                using (LightFtpServer server = new LightFtpServer())
                {
                    int port = FindFreePort();
                    server.Start(root, "tester", "s3cret", port, certificate);
                    Assert(server.IsRunning, "FTPS server should be running");

                    using (TcpClient client = new TcpClient())
                    {
                        client.Connect("127.0.0.1", port);
                        using (NetworkStream stream = client.GetStream())
                        using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, true))
                        using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true))
                        {
                            writer.NewLine = "\r\n";
                            writer.AutoFlush = true;
                            Assert(reader.ReadLine().StartsWith("220 ", StringComparison.Ordinal), "FTPS greeting");
                            SendFtp(writer, "FEAT");
                            Assert(reader.ReadLine().StartsWith("211-", StringComparison.Ordinal), "FTPS FEAT response");
                            bool advertisedAuthTls = false;
                            while (true)
                            {
                                string line = reader.ReadLine();
                                if (line == null) break;
                                if (line.StartsWith(" AUTH TLS", StringComparison.Ordinal)) advertisedAuthTls = true;
                                if (line.StartsWith("211 ", StringComparison.Ordinal)) break;
                            }
                            Assert(advertisedAuthTls, "FTPS FEAT should advertise AUTH TLS");
                            SendFtp(writer, "USER tester");
                            Assert(reader.ReadLine().StartsWith("534 ", StringComparison.Ordinal), "plaintext USER must be rejected when FTPS is enabled");
                        }
                    }

                    SiteProfile site = new SiteProfile();
                    site.Id = "built-in-ftps";
                    site.Name = "Built-in FTPS";
                    site.Host = "127.0.0.1";
                    site.Port = port;
                    site.Username = "tester";
                    site.Password = "s3cret";
                    site.RemotePath = "/";
                    site.Protocol = "ftps";
                    site.TrustInvalidCertificate = true;
                    site.PassiveMode = true;

                    using (FtpClientService service = new FtpClientService(site))
                    {
                        List<FileEntry> initial = service.Connect(CancellationToken.None);
                        Assert(initial.Any(e => e.Name == "welcome.txt" && !e.IsDirectory), "FTPS initial listing should contain welcome.txt");
                        string uploadPath = Path.Combine(local, "secure.txt");
                        File.WriteAllText(uploadPath, "encrypted transport");
                        service.UploadFile(uploadPath, "/secure.txt", null, CancellationToken.None);
                        Equal("encrypted transport", File.ReadAllText(Path.Combine(root, "secure.txt")), "FTPS upload content");
                        string downloadPath = Path.Combine(local, "secure-download.txt");
                        service.DownloadFile("/secure.txt", downloadPath, null, CancellationToken.None);
                        Equal("encrypted transport", File.ReadAllText(downloadPath), "FTPS download content");
                        Assert(service.ListDirectory("/", CancellationToken.None).Any(e => e.Name == "secure.txt"), "FTPS upload should be listed");
                    }

                    SiteProfile wrong = site.Clone();
                    wrong.Password = "wrong-password";
                    bool rejected = false;
                    using (FtpClientService badClient = new FtpClientService(wrong))
                    {
                        try
                        {
                            badClient.Connect(CancellationToken.None);
                        }
                        catch (FtpClientException)
                        {
                            rejected = true;
                        }
                    }
                    Assert(rejected, "FTPS server should reject a wrong password");
                    server.Stop();
                    Assert(!server.IsRunning, "FTPS server should stop");
                }
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        private static int FindFreePort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private static void TestFtpServerProtocolGuard()
        {
            string work = Path.Combine(Path.GetTempPath(), "powerftp-serve-guard-" + Guid.NewGuid().ToString("N"));
            string root = Path.Combine(work, "root");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(work, "outside.txt"), "must-not-be-reachable");
            int port = FindFreePort();
            try
            {
                using (LightFtpServer server = new LightFtpServer())
                {
                    server.Start(root, "tester", "s3cret", port);
                    using (TcpClient client = new TcpClient())
                    {
                        client.Connect("127.0.0.1", port);
                        using (NetworkStream stream = client.GetStream())
                        using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, true))
                        using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true))
                        {
                            writer.NewLine = "\r\n";
                            writer.AutoFlush = true;
                            Assert(reader.ReadLine().StartsWith("220 ", StringComparison.Ordinal), "server greeting");

                            SendFtp(writer, "PWD");
                            Assert(reader.ReadLine().StartsWith("530 ", StringComparison.Ordinal), "PWD before login must be rejected");

                            SendFtp(writer, "USER tester");
                            Assert(reader.ReadLine().StartsWith("331 ", StringComparison.Ordinal), "USER should request a password");
                            SendFtp(writer, "PASS s3cret");
                            Assert(reader.ReadLine().StartsWith("230 ", StringComparison.Ordinal), "login should succeed");

                            // Parent traversal is clamped to the receive folder.
                            SendFtp(writer, "CWD /../");
                            Assert(reader.ReadLine().StartsWith("250 ", StringComparison.Ordinal), "CWD /../ should stay at the root");
                            SendFtp(writer, "PWD");
                            Assert(reader.ReadLine().StartsWith("257 \"/\"", StringComparison.Ordinal), "root should still be the current directory");
                            SendFtp(writer, "SIZE ../outside.txt");
                            Assert(reader.ReadLine().StartsWith("550 ", StringComparison.Ordinal), "SIZE must not see a sibling of the receive folder");
                            SendFtp(writer, "RETR ../outside.txt");
                            Assert(reader.ReadLine().StartsWith("550 ", StringComparison.Ordinal), "RETR must not see a sibling of the receive folder");
                            SendFtp(writer, "CWD C:\\Windows");
                            Assert(reader.ReadLine().StartsWith("550 ", StringComparison.Ordinal), "an absolute Windows path must be rejected");

                            SendFtp(writer, "PORT 127,0,0,1,10,10");
                            Assert(reader.ReadLine().StartsWith("502 ", StringComparison.Ordinal), "active mode should be rejected clearly");
                            SendFtp(writer, "QUIT");
                            Assert(reader.ReadLine().StartsWith("221 ", StringComparison.Ordinal), "QUIT should close the session");
                        }
                    }
                    server.Stop();
                }
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        private static void SendFtp(StreamWriter writer, string command)
        {
            writer.WriteLine(command);
        }
    }
}
