using System;
using System.Collections.Generic;
using System.IO;

namespace PowerFTP
{
    /// <summary>
    /// Deletes local files and folders recursively. Read-only flags are cleared,
    /// and one failed item no longer stops the rest of the selection from being
    /// attempted. Failures are returned as path/message pairs for the UI.
    /// </summary>
    public static class LocalFileDeletion
    {
        public static List<string> DeletePaths(IEnumerable<string> paths)
        {
            List<string> failures = new List<string>();
            if (paths == null) return failures;
            foreach (string path in paths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                DeletePath(path, failures);
            }
            return failures;
        }

        private static bool DeletePath(string path, List<string> failures)
        {
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(path);
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception ex)
            {
                AddFailure(failures, path, ex);
                return false;
            }

            bool isDirectory = (attributes & FileAttributes.Directory) != 0;
            bool isReparsePoint = (attributes & FileAttributes.ReparsePoint) != 0;
            if (isDirectory)
            {
                if (!isReparsePoint)
                {
                    FileSystemInfo[] children;
                    try
                    {
                        children = new DirectoryInfo(path).GetFileSystemInfos();
                    }
                    catch (DirectoryNotFoundException)
                    {
                        return true;
                    }
                    catch (Exception ex)
                    {
                        AddFailure(failures, path, ex);
                        return false;
                    }
                    bool childrenDeleted = true;
                    for (int i = 0; i < children.Length; i++)
                    {
                        if (!DeletePath(children[i].FullName, failures)) childrenDeleted = false;
                    }
                    if (!childrenDeleted) return false;
                }
                try
                {
                    ClearReadOnly(path, attributes);
                    Directory.Delete(path, false);
                    return true;
                }
                catch (DirectoryNotFoundException)
                {
                    return true;
                }
                catch (Exception ex)
                {
                    AddFailure(failures, path, ex);
                    return false;
                }
            }

            try
            {
                ClearReadOnly(path, attributes);
                File.Delete(path);
                return true;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception ex)
            {
                AddFailure(failures, path, ex);
                return false;
            }
        }

        private static void ClearReadOnly(string path, FileAttributes attributes)
        {
            if ((attributes & FileAttributes.ReadOnly) == 0) return;
            FileAttributes current = File.GetAttributes(path);
            if ((current & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, current & ~FileAttributes.ReadOnly);
            }
        }

        private static void AddFailure(List<string> failures, string path, Exception ex)
        {
            string message = "";
            try { message = ex.Message; } catch { }
            failures.Add(path + "  -  " + message);
        }
    }
}
