using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerFTP
{
    /// <summary>
    /// Parses the traditional Unix "ls -l" and DOS/IIS directory listing formats
    /// returned by FTP servers for LIST, plus the machine-readable MLSx format
    /// returned by MLSD. FTP does not define a mandatory LIST format.
    /// </summary>
    public static class ListingParser
    {
        private static readonly Regex UnixWithGroup = new Regex(
            @"^(?<type>[-dlbcps])(?<perms>[rwxstST-]{9})(?<modeSuffix>[+.@]?)\s+(?<links>\d+)\s+(?<owner>\S+)\s+(?<group>\S+)\s+(?<size>\d+)\s+(?<mon>[A-Za-z]{3})\s+(?<day>\d{1,2})\s+(?<when>\d{4}|\d{1,2}:\d{2})\s+(?<name>.+)$",
            RegexOptions.Compiled);

        private static readonly Regex UnixWithoutGroup = new Regex(
            @"^(?<type>[-dlbcps])(?<perms>[rwxstST-]{9})(?<modeSuffix>[+.@]?)\s+(?<links>\d+)\s+(?<owner>\S+)\s+(?<size>\d+)\s+(?<mon>[A-Za-z]{3})\s+(?<day>\d{1,2})\s+(?<when>\d{4}|\d{1,2}:\d{2})\s+(?<name>.+)$",
            RegexOptions.Compiled);

        private static readonly Regex DosListing = new Regex(
            @"^(?<date>\d{1,2}[-/]\d{1,2}[-/]\d{2,4})\s+(?<time>\d{1,2}:\d{2}(?::\d{2})?\s*(?:[AP]M)?)\s+(?<size><DIR>|\d+)\s+(?<name>.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static List<FileEntry> Parse(string listingText)
        {
            List<FileEntry> result = new List<FileEntry>();
            if (string.IsNullOrEmpty(listingText)) return result;

            string[] lines = listingText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                FileEntry entry = TryParseLine(lines[i]);
                if (entry != null) result.Add(entry);
            }
            return result;
        }

        public static List<FileEntry> ParseMlsd(string listingText)
        {
            List<FileEntry> result = new List<FileEntry>();
            if (string.IsNullOrEmpty(listingText)) return result;

            string[] lines = listingText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                FileEntry entry = TryParseMlsdLine(lines[i]);
                if (entry != null) result.Add(entry);
            }
            return result;
        }

        public static FileEntry TryParseMlsdLine(string rawLine)
        {
            if (rawLine == null) return null;
            string line = rawLine.TrimEnd('\r', '\n');
            if (line.Length == 0) return null;

            int separator = line.IndexOf(' ');
            if (separator <= 0) return null;

            string facts = line.Substring(0, separator);
            string name = line.Substring(separator + 1);
            if (name.Length == 0) return null;

            string type = "";
            long size = 0;
            DateTime modified = DateTime.MinValue;
            string owner = "";
            string[] parts = facts.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                int equals = part.IndexOf('=');
                if (equals <= 0) continue;
                string key = part.Substring(0, equals);
                string value = part.Substring(equals + 1);
                if (string.Equals(key, "type", StringComparison.OrdinalIgnoreCase))
                {
                    type = value;
                }
                else if (string.Equals(key, "size", StringComparison.OrdinalIgnoreCase))
                {
                    long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size);
                }
                else if (string.Equals(key, "modify", StringComparison.OrdinalIgnoreCase))
                {
                    modified = ParseMlsdDate(value);
                }
                else if (string.Equals(key, "UNIX.owner", StringComparison.OrdinalIgnoreCase))
                {
                    owner = value;
                }
            }

            if (string.Equals(type, "cdir", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "pdir", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            if (type.Length == 0) return null;
            if (name == "." || name == "..") return null;

            FileEntry entry = new FileEntry();
            entry.Name = name;
            entry.IsDirectory = string.Equals(type, "dir", StringComparison.OrdinalIgnoreCase);
            entry.IsHidden = name.StartsWith(".", StringComparison.Ordinal);
            entry.Size = entry.IsDirectory ? 0 : size;
            entry.Modified = modified;
            entry.Owner = owner;
            return entry;
        }

        private static DateTime ParseMlsdDate(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length < 14) return DateTime.MinValue;
            DateTime parsed;
            if (!DateTime.TryParseExact(
                value.Substring(0, 14),
                "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out parsed))
            {
                return DateTime.MinValue;
            }
            return parsed.ToLocalTime();
        }

        public static FileEntry TryParseLine(string rawLine)
        {
            if (rawLine == null) return null;
            string line = rawLine.TrimEnd('\r', '\n');
            if (line.Length == 0) return null;
            string trimmed = line.TrimStart();
            if (trimmed.Length == 0) return null;
            if (trimmed.StartsWith("total ", StringComparison.OrdinalIgnoreCase)) return null;

            Match match = UnixWithGroup.Match(trimmed);
            if (!match.Success) match = UnixWithoutGroup.Match(trimmed);
            if (match.Success) return FromUnix(match);

            match = DosListing.Match(trimmed);
            if (match.Success) return FromDos(match);

            return null;
        }

        private static FileEntry FromUnix(Match match)
        {
            string type = match.Groups["type"].Value;
            string name = match.Groups["name"].Value.TrimEnd();
            if (name.Length == 0) return null;

            if (type == "l")
            {
                int arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
                if (arrow > 0) name = name.Substring(0, arrow);
            }

            if (name == "." || name == "..") return null;

            long size = 0;
            long.TryParse(match.Groups["size"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out size);
            DateTime modified = ParseUnixDate(
                match.Groups["mon"].Value,
                match.Groups["day"].Value,
                match.Groups["when"].Value);

            FileEntry entry = new FileEntry();
            entry.Name = name;
            entry.IsDirectory = type == "d";
            entry.IsHidden = name.StartsWith(".", StringComparison.Ordinal);
            entry.Size = entry.IsDirectory ? 0 : size;
            entry.Modified = modified;
            entry.Permission = type + match.Groups["perms"].Value + match.Groups["modeSuffix"].Value;
            entry.Owner = match.Groups["owner"].Value;
            return entry;
        }

        private static FileEntry FromDos(Match match)
        {
            string name = match.Groups["name"].Value.TrimEnd();
            if (name.Length == 0 || name == "." || name == "..") return null;

            string sizeText = match.Groups["size"].Value;
            bool isDirectory = string.Equals(sizeText, "<DIR>", StringComparison.OrdinalIgnoreCase);

            long size = 0;
            if (!isDirectory)
            {
                long.TryParse(sizeText, NumberStyles.None, CultureInfo.InvariantCulture, out size);
            }

            DateTime modified = ParseDosDate(match.Groups["date"].Value, match.Groups["time"].Value);

            FileEntry entry = new FileEntry();
            entry.Name = name;
            entry.IsDirectory = isDirectory;
            entry.IsHidden = name.StartsWith(".", StringComparison.Ordinal);
            entry.Size = size;
            entry.Modified = modified;
            return entry;
        }

        private static DateTime ParseUnixDate(string monthText, string dayText, string whenText)
        {
            try
            {
                DateTime baseDate = DateTime.ParseExact(
                    monthText + " " + dayText,
                    "MMM d",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces);

                int month = baseDate.Month;
                int day = baseDate.Day;
                int hour = 0;
                int minute = 0;
                int year;

                if (whenText.IndexOf(':') >= 0)
                {
                    string[] timeParts = whenText.Split(':');
                    hour = int.Parse(timeParts[0], CultureInfo.InvariantCulture);
                    minute = int.Parse(timeParts[1], CultureInfo.InvariantCulture);
                    year = DateTime.Now.Year;
                    DateTime candidate = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
                    // A time-only listing from a server is for the most recent occurrence.
                    if (candidate > DateTime.Now.AddDays(1)) candidate = candidate.AddYears(-1);
                    return candidate;
                }

                year = int.Parse(whenText, CultureInfo.InvariantCulture);
                return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private static DateTime ParseDosDate(string dateText, string timeText)
        {
            try
            {
                char separator = dateText.IndexOf('/') >= 0 ? '/' : '-';
                string[] dateParts = dateText.Split(separator);
                if (dateParts.Length != 3) return DateTime.MinValue;

                int month = int.Parse(dateParts[0], CultureInfo.InvariantCulture);
                int day = int.Parse(dateParts[1], CultureInfo.InvariantCulture);
                int year = int.Parse(dateParts[2], CultureInfo.InvariantCulture);
                if (year < 100) year += (year < 70 ? 2000 : 1900);

                string normalizedTime = timeText.Trim().ToUpperInvariant().Replace(".", "");
                if ((normalizedTime.EndsWith("AM", StringComparison.Ordinal) || normalizedTime.EndsWith("PM", StringComparison.Ordinal))
                    && normalizedTime.Length > 2 && normalizedTime[normalizedTime.Length - 3] != ' ')
                {
                    normalizedTime = normalizedTime.Substring(0, normalizedTime.Length - 2) + " " + normalizedTime.Substring(normalizedTime.Length - 2);
                }
                string[] formats = new string[]
                {
                    "h:mm tt", "hh:mm tt", "h:mm:ss tt", "hh:mm:ss tt",
                    "H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"
                };
                DateTime time;
                if (!DateTime.TryParseExact(normalizedTime, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                {
                    time = DateTime.MinValue;
                }

                return new DateTime(year, month, day, time.Hour, time.Minute, time.Second, DateTimeKind.Unspecified);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }
}
