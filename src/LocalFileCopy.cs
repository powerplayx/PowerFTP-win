using System;
using System.IO;

namespace PowerFTP
{
    /// <summary>
    /// Copies local files and folders into a destination without moving the source.
    /// Folder copies are recursive and skip symbolic links and junctions inside the
    /// source tree so the copy cannot loop back into itself.
    /// </summary>
    public static class LocalFileCopy
    {
        private const int MaxTreeDepth = 64;

        public static void CopyPath(string sourcePath, string destinationPath)
        {
            CopyPath(sourcePath, destinationPath, null);
        }

        public static void CopyPath(string sourcePath, string destinationPath, Action<string> currentItem)
        {
            if (string.IsNullOrEmpty(sourcePath)) throw new ArgumentException("A source path is required.", "sourcePath");
            if (string.IsNullOrEmpty(destinationPath)) throw new ArgumentException("A destination path is required.", "destinationPath");
            string source = Path.GetFullPath(sourcePath);
            string destination = Path.GetFullPath(destinationPath);

            if (File.Exists(source))
            {
                if (IsSamePath(source, destination)) throw new IOException("A file cannot be copied onto itself.");
                if (Directory.Exists(destination)) throw new IOException("A file cannot overwrite a folder.");
                string destinationDirectory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(destinationDirectory)) Directory.CreateDirectory(destinationDirectory);
                CopyFile(source, destination, currentItem);
                return;
            }
            if (Directory.Exists(source))
            {
                if (IsSameOrInside(destination, source)) throw new IOException("A folder cannot be copied into itself.");
                if (File.Exists(destination)) throw new IOException("A folder cannot overwrite a file.");
                if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked folders and junctions are not copied.");
                string destinationDirectory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(destinationDirectory)) Directory.CreateDirectory(destinationDirectory);
                CopyDirectory(source, destination, currentItem, 0);
                return;
            }
            throw new FileNotFoundException("The source item no longer exists.", source);
        }

        public static bool IsSamePath(string first, string second)
        {
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second)) return false;
            try
            {
                return string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsSameOrInside(string path, string directory)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(directory)) return false;
            try
            {
                string normalizedPath = Normalize(path);
                string normalizedDirectory = Normalize(directory);
                if (string.Equals(normalizedPath, normalizedDirectory, StringComparison.OrdinalIgnoreCase)) return true;
                string prefix = normalizedDirectory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                    ? normalizedDirectory
                    : normalizedDirectory + Path.DirectorySeparatorChar;
                return normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string Normalize(string path)
        {
            string full = Path.GetFullPath(path);
            if (full.Length > 3)
            {
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            return full;
        }

        private static void CopyFile(string source, string destination, Action<string> currentItem)
        {
            if (File.Exists(destination))
            {
                FileAttributes attributes = File.GetAttributes(destination);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(destination, attributes & ~FileAttributes.ReadOnly);
                }
            }
            if (currentItem != null) currentItem(Path.GetFileName(source));
            File.Copy(source, destination, true);
            try
            {
                File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));
            }
            catch
            {
            }
        }

        private static void CopyDirectory(string source, string destination, Action<string> currentItem, int depth)
        {
            if (depth > MaxTreeDepth) throw new IOException("The folder tree is too deep to copy safely.");
            DirectoryInfo sourceInfo = new DirectoryInfo(source);
            Directory.CreateDirectory(destination);

            FileInfo[] files = sourceInfo.GetFiles();
            for (int i = 0; i < files.Length; i++)
            {
                FileInfo file = files[i];
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                CopyFile(file.FullName, Path.Combine(destination, file.Name), currentItem);
            }

            DirectoryInfo[] directories = sourceInfo.GetDirectories();
            for (int i = 0; i < directories.Length; i++)
            {
                DirectoryInfo child = directories[i];
                if ((child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                CopyDirectory(child.FullName, Path.Combine(destination, child.Name), currentItem, depth + 1);
            }

            try
            {
                Directory.SetLastWriteTimeUtc(destination, sourceInfo.LastWriteTimeUtc);
            }
            catch
            {
            }
        }
    }
}
