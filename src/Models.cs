using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace PowerFTP
{
    public sealed class SiteProfile
    {
        public string Id = "";
        public string Name = "";
        public string Host = "";
        public int Port = 21;
        public string Protocol = "ftp";
        public string Username = "";
        public string Password = "";
        public string RemotePath = "/";
        public string LocalPath = "";
        public bool PassiveMode = true;
        public bool TrustInvalidCertificate = false;

        public bool UseTls
        {
            get { return string.Equals(Protocol, "ftps", StringComparison.OrdinalIgnoreCase); }
        }

        public string ProtocolLabel
        {
            get { return UseTls ? "FTPS (TLS)" : "FTP"; }
        }

        public string UserLabel
        {
            get { return string.IsNullOrWhiteSpace(Username) ? "anonymous" : Username; }
        }

        public string EndpointLabel
        {
            get { return UserLabel + "@" + Host + ":" + Port.ToString(); }
        }

        public SiteProfile Clone()
        {
            return (SiteProfile)MemberwiseClone();
        }
    }

    public static class AppZoom
    {
        public const int DefaultPercent = 100;
        public static readonly int[] SupportedPercents = new int[] { 80, 100, 125, 150 };

        public static int Normalize(int percent)
        {
            int best = DefaultPercent;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < SupportedPercents.Length; i++)
            {
                int distance = Math.Abs(percent - SupportedPercents[i]);
                if (distance < bestDistance)
                {
                    best = SupportedPercents[i];
                    bestDistance = distance;
                }
            }
            return best;
        }
    }

    public static class PaneModes
    {
        public const string Local = "local";
        public const string Both = "both";
        public const string Remote = "remote";

        public static bool IsValid(string mode)
        {
            string normalized = (mode ?? "").Trim().ToLowerInvariant();
            return normalized == Local || normalized == Both || normalized == Remote;
        }

        public static string Normalize(string mode)
        {
            string normalized = (mode ?? "").Trim().ToLowerInvariant();
            if (normalized == Local || normalized == Remote) return normalized;
            return Both;
        }

        public static string DisplayName(string mode)
        {
            string normalized = Normalize(mode);
            if (normalized == Local) return "Local";
            if (normalized == Remote) return "Remote";
            return "Both";
        }
    }

    public sealed class ReceiverInvite
    {
        public string Host = "";
        public int Port = 2121;
        public bool UseTls = true;
        public string Username = "";
        public string Password = "";
        public string RemotePath = "/";
        public bool PassiveMode = true;
        public bool TrustInvalidCertificate = false;
    }

    /// <summary>
    /// Builds the receiver invite link understood by PowerFTP mobile's QR scanner.
    /// Keep the field names, order, and URL encoding compatible with its ReceiverLink parser.
    /// </summary>
    public static class ReceiverLink
    {
        public const string Prefix = "powerftp://receiver?";

        public static string Encode(ReceiverInvite invite)
        {
            if (invite == null) throw new ArgumentNullException("invite");
            StringBuilder builder = new StringBuilder(Prefix);
            Append(builder, "v", "1");
            Append(builder, "host", invite.Host ?? "");
            Append(builder, "port", invite.Port.ToString(CultureInfo.InvariantCulture));
            Append(builder, "tls", invite.UseTls ? "1" : "0");
            Append(builder, "user", invite.Username ?? "");
            Append(builder, "pass", invite.Password ?? "");
            Append(builder, "path", string.IsNullOrEmpty(invite.RemotePath) ? "/" : invite.RemotePath);
            Append(builder, "passive", invite.PassiveMode ? "1" : "0");
            Append(builder, "trust", invite.TrustInvalidCertificate ? "1" : "0");
            return builder.ToString();
        }

        private static void Append(StringBuilder builder, string key, string value)
        {
            if (builder.Length > Prefix.Length) builder.Append('&');
            builder.Append(key);
            builder.Append('=');
            builder.Append(Uri.EscapeDataString(value ?? ""));
        }
    }

    public sealed class AppSettings
    {
        public string Theme = "dark";
        public string LastSiteId = "";
        public string LocalPath = "";
        public int WindowWidth = 1400;
        public int WindowHeight = 840;
        public bool Maximized = false;
        public bool ShowRemotePane = true;
        public bool ShowHiddenFiles = false;
        public int ZoomPercent = AppZoom.DefaultPercent;
        public string PaneMode = PaneModes.Both;
        public string ServeRoot = "";
        public string ServeUsername = "";
        public string ServePassword = "";
        public int ServePort = 2121;
        public bool ServeUseTls = true;
    }

    public sealed class FileEntry
    {
        public string Name = "";
        public bool IsDirectory = false;
        public bool IsHidden = false;
        public long Size = 0;
        public DateTime Modified = DateTime.MinValue;
        public string Permission = "";
        public string Owner = "";

        public string FileExtension
        {
            get { return IsDirectory ? "" : ExtractExtension(Name); }
        }

        public static bool IsLocalHidden(string name, FileAttributes attributes)
        {
            if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) return true;
            return !string.IsNullOrEmpty(name) && name.StartsWith(".", StringComparison.Ordinal);
        }

        public static string ExtractExtension(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return "";
            string trimmed = fileName.TrimEnd(' ', '.');
            int dot = trimmed.LastIndexOf('.');
            if (dot <= 0 || dot >= trimmed.Length - 1) return "";
            return trimmed.Substring(dot + 1).Trim();
        }

        public FileEntry Clone()
        {
            return (FileEntry)MemberwiseClone();
        }
    }

    public sealed class FtpClientException : Exception
    {
        public FtpClientException(string message) : base(message) { }
        public FtpClientException(string message, Exception inner) : base(message, inner) { }
    }
}
