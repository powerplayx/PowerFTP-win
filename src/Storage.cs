using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PowerFTP
{
    /// <summary>
    /// Stores saved sites and app preferences. Site passwords are encrypted for the
    /// current Windows user with DPAPI before they touch disk. Export is explicit:
    /// passwords are omitted unless the caller opts in.
    /// </summary>
    public sealed class Storage
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PowerFTP.site-password.v1");
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public readonly string DataDirectory;
        public readonly string SitesFilePath;
        public readonly string SettingsFilePath;
        public string LastError = "";

        public Storage()
            : this(ResolveDefaultDataDirectory())
        {
        }

        public Storage(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("A data directory is required.");
            DataDirectory = Path.GetFullPath(dataDirectory);
            SitesFilePath = Path.Combine(DataDirectory, "sites.json");
            SettingsFilePath = Path.Combine(DataDirectory, "settings.json");
        }

        public static string ResolveDefaultDataDirectory()
        {
            string overrideDir = Environment.GetEnvironmentVariable("POWERFTP_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDir)) return overrideDir.Trim();
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "PowerFTP");
        }

        public List<SiteProfile> LoadSites()
        {
            LastError = "";
            List<SiteProfile> result = new List<SiteProfile>();
            if (!File.Exists(SitesFilePath)) return result;

            try
            {
                string json = File.ReadAllText(SitesFilePath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                StoredSiteFile file = serializer.Deserialize<StoredSiteFile>(json);
                if (file == null || file.Sites == null) return result;

                HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (StoredSite stored in file.Sites)
                {
                    if (stored == null || string.IsNullOrWhiteSpace(stored.Host)) continue;
                    SiteProfile site = new SiteProfile();
                    site.Id = string.IsNullOrWhiteSpace(stored.Id) ? Guid.NewGuid().ToString("N") : stored.Id;
                    if (!ids.Add(site.Id)) site.Id = Guid.NewGuid().ToString("N");
                    site.Name = string.IsNullOrWhiteSpace(stored.Name) ? stored.Host : stored.Name;
                    site.Host = stored.Host.Trim();
                    site.Port = stored.Port > 0 && stored.Port <= 65535 ? stored.Port : 21;
                    site.Protocol = string.Equals(stored.Protocol, "ftps", StringComparison.OrdinalIgnoreCase) ? "ftps" : "ftp";
                    site.Username = stored.Username ?? "";
                    site.Password = Unprotect(stored.PasswordProtected);
                    site.RemotePath = string.IsNullOrWhiteSpace(stored.RemotePath) ? "/" : stored.RemotePath.Trim();
                    site.LocalPath = stored.LocalPath ?? "";
                    site.PassiveMode = stored.PassiveMode;
                    site.TrustInvalidCertificate = stored.TrustInvalidCertificate;
                    result.Add(site);
                }
            }
            catch (Exception ex)
            {
                LastError = "Could not read saved sites: " + ex.Message;
                return new List<SiteProfile>();
            }
            return result;
        }

        public void SaveSites(IEnumerable<SiteProfile> sites)
        {
            Directory.CreateDirectory(DataDirectory);
            StoredSiteFile file = new StoredSiteFile();
            file.Version = 1;
            file.Sites = new List<StoredSite>();
            if (sites != null)
            {
                foreach (SiteProfile site in sites)
                {
                    if (site == null) continue;
                    StoredSite stored = new StoredSite();
                    stored.Id = site.Id;
                    stored.Name = site.Name;
                    stored.Host = site.Host;
                    stored.Port = site.Port;
                    stored.Protocol = site.UseTls ? "ftps" : "ftp";
                    stored.Username = site.Username;
                    stored.PasswordProtected = Protect(site.Password);
                    stored.RemotePath = site.RemotePath;
                    stored.LocalPath = site.LocalPath;
                    stored.PassiveMode = site.PassiveMode;
                    stored.TrustInvalidCertificate = site.TrustInvalidCertificate;
                    file.Sites.Add(stored);
                }
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            WriteFileAtomic(SitesFilePath, serializer.Serialize(file));
        }

        public AppSettings LoadSettings()
        {
            AppSettings defaults = new AppSettings();
            if (!File.Exists(SettingsFilePath)) return defaults;
            try
            {
                string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                StoredSettings stored = serializer.Deserialize<StoredSettings>(json);
                if (stored == null) return defaults;

                AppSettings settings = new AppSettings();
                string theme = (stored.Theme ?? "").Trim().ToLowerInvariant();
                settings.Theme = (theme == "light" || theme == "blue") ? theme : "dark";
                settings.LastSiteId = stored.LastSiteId ?? "";
                settings.LocalPath = stored.LocalPath ?? "";
                settings.WindowWidth = stored.WindowWidth > 600 ? stored.WindowWidth : defaults.WindowWidth;
                settings.WindowHeight = stored.WindowHeight > 400 ? stored.WindowHeight : defaults.WindowHeight;
                settings.Maximized = stored.Maximized;
                // Settings files written before the remote-pane toggle existed omit this
                // field; the remote pane should be visible by default for those users.
                settings.ShowRemotePane = stored.ShowRemotePane ?? true;
                string paneMode = stored.PaneMode;
                if (!PaneModes.IsValid(paneMode))
                {
                    paneMode = settings.ShowRemotePane ? PaneModes.Both : PaneModes.Local;
                }
                settings.PaneMode = PaneModes.Normalize(paneMode);
                settings.ShowRemotePane = settings.PaneMode != PaneModes.Local;
                settings.ShowHiddenFiles = stored.ShowHiddenFiles ?? false;
                settings.ZoomPercent = AppZoom.Normalize(stored.ZoomPercent ?? AppZoom.DefaultPercent);
                settings.ServeRoot = stored.ServeRoot ?? "";
                settings.ServeUsername = stored.ServeUsername ?? "";
                settings.ServePassword = Unprotect(stored.ServePasswordProtected);
                settings.ServePort = stored.ServePort > 0 && stored.ServePort <= 65535 ? stored.ServePort : defaults.ServePort;
                // Older settings files predate FTPS support. Default Serve to encrypted
                // explicit TLS unless the user explicitly chose plain FTP.
                settings.ServeUseTls = stored.ServeUseTls ?? true;
                return settings;
            }
            catch (Exception ex)
            {
                LastError = "Could not read settings: " + ex.Message;
                return defaults;
            }
        }

        public void SaveSettings(AppSettings settings)
        {
            if (settings == null) return;
            Directory.CreateDirectory(DataDirectory);
            StoredSettings stored = new StoredSettings();
            stored.Theme = settings.Theme;
            stored.LastSiteId = settings.LastSiteId ?? "";
            stored.LocalPath = settings.LocalPath ?? "";
            stored.WindowWidth = settings.WindowWidth;
            stored.WindowHeight = settings.WindowHeight;
            stored.Maximized = settings.Maximized;
            stored.ShowRemotePane = settings.ShowRemotePane;
            stored.PaneMode = PaneModes.Normalize(settings.PaneMode);
            stored.ShowRemotePane = stored.PaneMode != PaneModes.Local;
            stored.ShowHiddenFiles = settings.ShowHiddenFiles;
            stored.ZoomPercent = settings.ZoomPercent;
            stored.ServeRoot = settings.ServeRoot ?? "";
            stored.ServeUsername = settings.ServeUsername ?? "";
            stored.ServePasswordProtected = Protect(settings.ServePassword);
            stored.ServePort = settings.ServePort;
            stored.ServeUseTls = settings.ServeUseTls;
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            WriteFileAtomic(SettingsFilePath, serializer.Serialize(stored));
        }

        /// <summary>
        /// Builds a portable JSON export. Passwords are omitted from the document
        /// unless explicitly requested; when requested they are plain text by design
        /// so the profile can be imported on another computer.
        /// </summary>
        public string ExportSitesJson(IEnumerable<SiteProfile> sites, bool includePasswords)
        {
            List<SiteProfile> list = new List<SiteProfile>();
            if (sites != null)
            {
                foreach (SiteProfile site in sites)
                {
                    if (site != null) list.Add(site);
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"format\": \"PowerFTP-sites\",\n");
            sb.Append("  \"version\": 1,\n");
            sb.Append("  \"application\": \"PowerFTP\",\n");
            sb.Append("  \"exportedAt\": ").Append(Quote(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))).Append(",\n");
            sb.Append("  \"includePasswords\": ").Append(includePasswords ? "true" : "false").Append(",\n");
            sb.Append("  \"siteCount\": ").Append(list.Count.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"sites\": [\n");
            for (int i = 0; i < list.Count; i++)
            {
                SiteProfile site = list[i];
                sb.Append("    {\n");
                sb.Append("      \"name\": ").Append(Quote(site.Name ?? "")).Append(",\n");
                sb.Append("      \"host\": ").Append(Quote(site.Host ?? "")).Append(",\n");
                sb.Append("      \"port\": ").Append(site.Port.ToString(CultureInfo.InvariantCulture)).Append(",\n");
                sb.Append("      \"protocol\": ").Append(Quote(site.UseTls ? "ftps" : "ftp")).Append(",\n");
                sb.Append("      \"username\": ").Append(Quote(site.Username ?? "")).Append(",\n");
                if (includePasswords)
                {
                    sb.Append("      \"password\": ").Append(Quote(site.Password ?? "")).Append(",\n");
                }
                sb.Append("      \"remotePath\": ").Append(Quote(site.RemotePath ?? "/")).Append(",\n");
                sb.Append("      \"localPath\": ").Append(Quote(site.LocalPath ?? "")).Append(",\n");
                sb.Append("      \"passiveMode\": ").Append(site.PassiveMode ? "true" : "false").Append(",\n");
                sb.Append("      \"trustInvalidCertificate\": ").Append(site.TrustInvalidCertificate ? "true" : "false").Append("\n");
                sb.Append("    }");
                if (i < list.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        /// <summary>
        /// Reads a PowerFTP sites export. Every imported site receives a fresh ID so an
        /// import never overwrites an existing profile. Sites without a host are skipped.
        /// </summary>
        public List<SiteProfile> ImportSitesJson(string json, out int skipped)
        {
            skipped = 0;
            List<SiteProfile> result = new List<SiteProfile>();
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("The file is empty.");

            object rootObject;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                rootObject = serializer.DeserializeObject(json);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("The file is not valid JSON: " + ex.Message, ex);
            }

            Dictionary<string, object> root = rootObject as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("The export file has an unexpected structure.");

            object sitesObject;
            if (!root.TryGetValue("sites", out sitesObject)) throw new InvalidDataException("The file does not contain a \"sites\" list.");
            object[] sites = sitesObject as object[];
            if (sites == null) throw new InvalidDataException("The \"sites\" field is not a list.");

            string format = GetString(root, "format", "");
            if (format.Length > 0 && !string.Equals(format, "PowerFTP-sites", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("This is not a PowerFTP sites export (format: " + format + ").");
            }

            foreach (object item in sites)
            {
                Dictionary<string, object> row = item as Dictionary<string, object>;
                if (row == null)
                {
                    skipped++;
                    continue;
                }

                string host = GetString(row, "host", "").Trim();
                if (host.Length == 0)
                {
                    skipped++;
                    continue;
                }

                SiteProfile site = new SiteProfile();
                site.Id = Guid.NewGuid().ToString("N");
                site.Name = GetString(row, "name", "").Trim();
                if (site.Name.Length == 0) site.Name = host;
                site.Host = host;
                site.Port = GetInt(row, "port", 21);
                if (site.Port < 1 || site.Port > 65535) site.Port = 21;
                string protocol = GetString(row, "protocol", "ftp").Trim().ToLowerInvariant();
                site.Protocol = (protocol == "ftps" || protocol == "ftpes" || protocol == "tls") ? "ftps" : "ftp";
                site.Username = GetString(row, "username", "");
                site.Password = GetString(row, "password", "");
                site.RemotePath = GetString(row, "remotePath", "/");
                if (site.RemotePath.Trim().Length == 0) site.RemotePath = "/";
                site.LocalPath = GetString(row, "localPath", "");
                site.PassiveMode = GetBool(row, "passiveMode", true);
                site.TrustInvalidCertificate = GetBool(row, "trustInvalidCertificate", false);
                result.Add(site);
            }

            return result;
        }

        public static string MakeUniqueName(string desired, IEnumerable<string> existingNames)
        {
            string baseName = string.IsNullOrWhiteSpace(desired) ? "Site" : desired.Trim();
            HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingNames != null)
            {
                foreach (string name in existingNames)
                {
                    if (name != null) existing.Add(name);
                }
            }

            if (!existing.Contains(baseName)) return baseName;
            for (int i = 2; i < 10000; i++)
            {
                string candidate = baseName + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                if (!existing.Contains(candidate)) return candidate;
            }
            return baseName + " (" + Guid.NewGuid().ToString("N").Substring(0, 6) + ")";
        }

        public static string Protect(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return "";
            byte[] data = Encoding.UTF8.GetBytes(plainText);
            byte[] encrypted = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(encrypted);
        }

        public static string Unprotect(string protectedText)
        {
            if (string.IsNullOrEmpty(protectedText)) return "";
            try
            {
                byte[] encrypted = Convert.FromBase64String(protectedText);
                byte[] data = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch
            {
                return "";
            }
        }

        private static void WriteFileAtomic(string path, string content)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, content, Utf8NoBom);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temp, path, null);
                    }
                    catch
                    {
                        // Some redirected or virtual folders do not support ReplaceFile.
                        File.Delete(path);
                        File.Move(temp, path);
                    }
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            catch
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                throw;
            }
        }

        private static string Quote(string value)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            return serializer.Serialize(value ?? "");
        }

        private static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return fallback;
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return fallback;
            try
            {
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return fallback;
            }
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return fallback;
            try
            {
                if (value is bool) return (bool)value;
                return Convert.ToBoolean(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return fallback;
            }
        }

        public sealed class StoredSiteFile
        {
            public int Version;
            public List<StoredSite> Sites;
        }

        public sealed class StoredSite
        {
            public string Id;
            public string Name;
            public string Host;
            public int Port;
            public string Protocol;
            public string Username;
            public string PasswordProtected;
            public string RemotePath;
            public string LocalPath;
            public bool PassiveMode;
            public bool TrustInvalidCertificate;
        }

        public sealed class StoredSettings
        {
            public string Theme;
            public string LastSiteId;
            public string LocalPath;
            public int WindowWidth;
            public int WindowHeight;
            public bool Maximized;
            public bool? ShowRemotePane;
            public string PaneMode;
            public bool? ShowHiddenFiles;
            public int? ZoomPercent;
            public string ServeRoot;
            public string ServeUsername;
            public string ServePasswordProtected;
            public int ServePort;
            public bool? ServeUseTls;
        }
    }
}
