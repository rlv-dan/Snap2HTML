using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace Snap2HTML
{
    public class EfuImportResult
    {
        public List<SnappedFolder> Folders { get; set; } = new List<SnappedFolder>();
        public string RootFolder { get; set; } = "";
        public List<string> Warnings { get; set; } = new List<string>();
        public int WarningCount { get; set; }
        public int DuplicateRecords { get; set; }
        public int SkippedRecords { get; set; }
    }

    public static class EfuImporter
    {
        private const int DirectoryAttributeBit = 16;
        private const int MaxStoredWarnings = 100;
        private const long FileTimeTicksPerSecond = 10000000L;
        private const long UnixEpochFileTime = 116444736000000000L;

        private class FolderData
        {
            public string Key { get; set; } = "";
            public string Name { get; set; } = "";
            public string ParentFullPath { get; set; }
            public string FullPath { get; set; } = "";
            public int Modified { get; set; }
            public bool HasExplicitRecord { get; set; }
            public Dictionary<string, SnappedFile> Files { get; set; } = new Dictionary<string, SnappedFile>(StringComparer.OrdinalIgnoreCase);
        }

        public static EfuImportResult Import(string efuPath, BackgroundWorker bgWorker = null)
        {
            if (string.IsNullOrWhiteSpace(efuPath))
            {
                throw new ArgumentException("No EFU file was selected.", nameof(efuPath));
            }

            if (!File.Exists(efuPath))
            {
                throw new FileNotFoundException("The EFU file was not found: " + efuPath, efuPath);
            }

            var result = new EfuImportResult();
            var folders = new Dictionary<string, FolderData>(StringComparer.OrdinalIgnoreCase);

            if (bgWorker != null && bgWorker.WorkerReportsProgress)
            {
                bgWorker.ReportProgress(0, "Reading EFU file...");
            }

            try
            {
                using (var reader = new StreamReader(efuPath, Encoding.UTF8, true))
                {
                    using (var parser = new TextFieldParser(reader))
                    {
                        parser.SetDelimiters(",");
                        parser.HasFieldsEnclosedInQuotes = true;
                        parser.TrimWhiteSpace = false;

                        string[] headerFields;
                        try
                        {
                            headerFields = parser.ReadFields();
                        }
                        catch (MalformedLineException ex)
                        {
                            throw new InvalidDataException("The EFU header could not be read: " + ex.Message, ex);
                        }

                        if (headerFields == null)
                        {
                            return CreateEmptyResult();
                        }

                        if (headerFields.Length > 0)
                        {
                            headerFields[0] = headerFields[0].TrimStart('\uFEFF');
                        }

                        int filenameIndex = FindColumn(headerFields, "Filename");
                        int sizeIndex = FindColumn(headerFields, "Size");
                        int modifiedIndex = FindColumn(headerFields, "Date Modified");
                        int attributesIndex = FindColumn(headerFields, "Attributes");

                        if (filenameIndex < 0)
                        {
                            throw new InvalidDataException("The EFU file does not contain a Filename column.");
                        }

                        if (sizeIndex < 0)
                        {
                            throw new InvalidDataException("The EFU file does not contain a Size column.");
                        }

                        if (modifiedIndex < 0)
                        {
                            throw new InvalidDataException("The EFU file does not contain a Date Modified column.");
                        }

                        if (attributesIndex < 0)
                        {
                            throw new InvalidDataException("The EFU file does not contain an Attributes column.");
                        }

                        int recordNumber = 1;
                        while (!parser.EndOfData)
                        {
                            if (bgWorker != null && bgWorker.CancellationPending)
                            {
                                return null;
                            }

                            string[] fields;
                            try
                            {
                                fields = parser.ReadFields();
                            }
                            catch (MalformedLineException ex)
                            {
                                result.SkippedRecords++;
                                AddWarning(result, "Line " + parser.ErrorLineNumber + ": malformed CSV record skipped. " + ex.Message);
                                continue;
                            }
                            catch (Exception ex)
                            {
                                result.SkippedRecords++;
                                AddWarning(result, "Line " + parser.LineNumber + ": record could not be read. " + ex.Message);
                                continue;
                            }

                            recordNumber++;

                            if (fields == null)
                            {
                                break;
                            }

                            if (fields.Length == 0 || IsBlankRecord(fields))
                            {
                                continue;
                            }

                            int sourceLineNumber = (int)Math.Min(int.MaxValue, parser.LineNumber);
                            ProcessRecord(result, folders, fields, recordNumber, sourceLineNumber, filenameIndex, sizeIndex, modifiedIndex, attributesIndex);

                            if (bgWorker != null && bgWorker.WorkerReportsProgress && recordNumber % 5000 == 0)
                            {
                                bgWorker.ReportProgress(0, "Reading EFU records... " + recordNumber.ToString(CultureInfo.InvariantCulture));
                            }
                        }
                    }
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new UnauthorizedAccessException("Access denied while reading the EFU file: " + efuPath + "\n\n" + ex.Message, ex);
            }
            catch (IOException ex)
            {
                throw new IOException("Could not read the EFU file: " + efuPath + "\n\n" + ex.Message, ex);
            }

            if (folders.Count == 0)
            {
                var emptyResult = CreateEmptyResult();
                emptyResult.Warnings = result.Warnings;
                emptyResult.WarningCount = result.WarningCount;
                emptyResult.SkippedRecords = result.SkippedRecords;
                emptyResult.DuplicateRecords = result.DuplicateRecords;
                return emptyResult;
            }

            if (bgWorker != null && bgWorker.WorkerReportsProgress)
            {
                bgWorker.ReportProgress(0, "Calculating folder sizes...");
            }

            BuildSortedResult(result, folders);
            return result;
        }

        public static int ConvertFileTimeToUnixTimestamp(long fileTime)
        {
            long minFileTimeForInt = UnixEpochFileTime + (long)int.MinValue * FileTimeTicksPerSecond;
            long maxFileTimeForInt = UnixEpochFileTime + (long)int.MaxValue * FileTimeTicksPerSecond;

            if (fileTime < minFileTimeForInt)
            {
                return int.MinValue;
            }

            if (fileTime > maxFileTimeForInt)
            {
                return int.MaxValue;
            }

            long unixSeconds = (fileTime - UnixEpochFileTime) / FileTimeTicksPerSecond;
            return (int)unixSeconds;
        }

        private static void ProcessRecord(
            EfuImportResult result,
            Dictionary<string, FolderData> folders,
            string[] fields,
            int recordNumber,
            int sourceLineNumber,
            int filenameIndex,
            int sizeIndex,
            int modifiedIndex,
            int attributesIndex)
        {
            string linePrefix = "Line " + sourceLineNumber + ":";

            int requiredFieldCount = Math.Max(filenameIndex, sizeIndex);
            requiredFieldCount = Math.Max(requiredFieldCount, modifiedIndex);
            requiredFieldCount = Math.Max(requiredFieldCount, attributesIndex);
            if (fields.Length <= requiredFieldCount)
            {
                result.SkippedRecords++;
                AddWarning(result, linePrefix + " incomplete record; required columns are missing.");
                return;
            }

            if (fields.Length <= filenameIndex || string.IsNullOrWhiteSpace(fields[filenameIndex]))
            {
                result.SkippedRecords++;
                AddWarning(result, linePrefix + " missing Filename; record skipped.");
                return;
            }

            string rawPath = fields[filenameIndex];
            int modified = ReadModifiedTimestamp(result, fields, modifiedIndex, linePrefix);
            long attributes = ReadAttributes(result, fields, attributesIndex, linePrefix);
            bool isDirectory = (attributes & DirectoryAttributeBit) == DirectoryAttributeBit;

            if (isDirectory)
            {
                string fullPath;
                if (!TryNormalizeDirectoryPath(rawPath, out fullPath))
                {
                    result.SkippedRecords++;
                    AddWarning(result, linePrefix + " invalid directory path; record skipped.");
                    return;
                }

                FolderData directory = EnsureFolder(folders, fullPath);
                if (directory.HasExplicitRecord)
                {
                    result.DuplicateRecords++;
                    return;
                }

                directory.Name = GetDirectoryNameForOutput(fullPath);
                directory.FullPath = fullPath;
                directory.ParentFullPath = GetParentDirectoryPath(fullPath);
                directory.Modified = modified;
                directory.HasExplicitRecord = true;
                return;
            }

            string parentFullPath;
            string fileName;
            if (!TryGetFilePath(rawPath, out parentFullPath, out fileName))
            {
                result.SkippedRecords++;
                AddWarning(result, linePrefix + " invalid file path; record skipped.");
                return;
            }

            if (fields.Length <= sizeIndex || string.IsNullOrWhiteSpace(fields[sizeIndex]))
            {
                result.SkippedRecords++;
                AddWarning(result, linePrefix + " ordinary file has no Size value; record skipped.");
                return;
            }

            long size;
            string sizeText = fields[sizeIndex].Trim();
            if (!long.TryParse(sizeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out size) || size < 0)
            {
                result.SkippedRecords++;
                AddWarning(result, linePrefix + " invalid Size value '" + sizeText + "'; record skipped.");
                return;
            }

            FolderData parentFolder = EnsureFolder(folders, parentFullPath);
            if (parentFolder.Files.ContainsKey(fileName))
            {
                result.DuplicateRecords++;
                return;
            }

            parentFolder.Files.Add(fileName, new SnappedFile(fileName, size, modified));
        }

        private static int ReadModifiedTimestamp(EfuImportResult result, string[] fields, int modifiedIndex, string linePrefix)
        {
            if (fields.Length <= modifiedIndex || string.IsNullOrWhiteSpace(fields[modifiedIndex]))
            {
                return 0;
            }

            string value = fields[modifiedIndex].Trim();
            long fileTime;
            if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out fileTime))
            {
                AddWarning(result, linePrefix + " invalid Date Modified FILETIME value '" + value + "'; timestamp set to 0.");
                return 0;
            }

            return ConvertFileTimeToUnixTimestamp(fileTime);
        }

        private static long ReadAttributes(EfuImportResult result, string[] fields, int attributesIndex, string linePrefix)
        {
            if (fields.Length <= attributesIndex || string.IsNullOrWhiteSpace(fields[attributesIndex]))
            {
                return 0;
            }

            string value = fields[attributesIndex].Trim();
            long attributes;
            if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out attributes))
            {
                AddWarning(result, linePrefix + " invalid Attributes value '" + value + "'; attributes set to 0.");
                return 0;
            }

            return attributes;
        }

        private static FolderData EnsureFolder(Dictionary<string, FolderData> folders, string fullPath)
        {
            FolderData existing;
            if (folders.TryGetValue(fullPath, out existing))
            {
                return existing;
            }

            string parentFullPath = GetParentDirectoryPath(fullPath);
            if (parentFullPath != null)
            {
                EnsureFolder(folders, parentFullPath);
            }

            var folder = new FolderData()
            {
                Key = fullPath,
                Name = GetDirectoryNameForOutput(fullPath),
                ParentFullPath = parentFullPath,
                FullPath = fullPath,
                Modified = 0,
                HasExplicitRecord = false
            };

            folders.Add(fullPath, folder);
            return folder;
        }

        private static void BuildSortedResult(EfuImportResult result, Dictionary<string, FolderData> folders)
        {
            var children = new Dictionary<string, List<FolderData>>(StringComparer.OrdinalIgnoreCase);
            foreach (FolderData folder in folders.Values)
            {
                children.Add(folder.Key, new List<FolderData>());
            }

            foreach (FolderData folder in folders.Values)
            {
                if (folder.ParentFullPath != null)
                {
                    List<FolderData> parentChildren;
                    if (children.TryGetValue(folder.ParentFullPath, out parentChildren))
                    {
                        parentChildren.Add(folder);
                    }
                }
            }

            var sizeCache = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var sortedFolders = new List<SnappedFolder>();
            foreach (FolderData folder in folders.Values)
            {
                long directSize = CalculateDirectSize(folder);
                long deepSize = CalculateDeepSizeForFolder(folder, children, sizeCache, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                string parentFullPath = folder.ParentFullPath;
                if (parentFullPath != null)
                {
                    FolderData parent;
                    if (folders.TryGetValue(parentFullPath, out parent))
                    {
                        parentFullPath = parent.FullPath;
                    }
                }

                var outputFolder = new SnappedFolder(folder.Name, parentFullPath, folder.FullPath, folder.Modified);
                outputFolder.Size = directSize;
                outputFolder.DeepSize = deepSize;
                outputFolder.Files.AddRange(folder.Files.Values.OrderByNatural(file => file.Name));
                sortedFolders.Add(outputFolder);
            }

            result.Folders = sortedFolders.OrderByNatural(folder => folder.FullPath).ToList();

            FolderData root;
            var roots = new List<FolderData>();
            foreach (FolderData folder in folders.Values)
            {
                if (folder.ParentFullPath == null)
                {
                    roots.Add(folder);
                }
            }

            if (roots.Count > 0)
            {
                roots = roots.OrderByNatural(folder => folder.FullPath).ToList();
                root = roots[0];
            }
            else
            {
                root = folders.Values.First();
            }

            result.RootFolder = root.FullPath;
        }

        private static long CalculateDirectSize(FolderData folder)
        {
            long size = 0;
            foreach (SnappedFile file in folder.Files.Values)
            {
                size = AddSize(size, file.Size);
            }
            return size;
        }

        private static long CalculateDeepSizeForFolder(FolderData folder, Dictionary<string, List<FolderData>> children, Dictionary<string, long> cache, HashSet<string> visiting)
        {
            long cachedSize;
            if (cache.TryGetValue(folder.Key, out cachedSize))
            {
                return cachedSize;
            }

            if (!visiting.Add(folder.Key))
            {
                return 0;
            }

            long size = CalculateDirectSize(folder);
            List<FolderData> childFolders;
            if (children.TryGetValue(folder.Key, out childFolders))
            {
                foreach (FolderData child in childFolders)
                {
                    size = AddSize(size, CalculateDeepSizeForFolder(child, children, cache, visiting));
                }
            }

            visiting.Remove(folder.Key);
            cache[folder.Key] = size;
            return size;
        }

        private static long AddSize(long current, long addition)
        {
            if (addition > 0 && current > long.MaxValue - addition)
            {
                return long.MaxValue;
            }
            return current + addition;
        }

        private static int FindColumn(string[] headerFields, string columnName)
        {
            for (int i = 0; i < headerFields.Length; i++)
            {
                string header = headerFields[i].Trim().TrimStart('\uFEFF');
                if (string.Equals(header, columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool IsBlankRecord(string[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(fields[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool TryGetFilePath(string rawPath, out string parentFullPath, out string fileName)
        {
            parentFullPath = "";
            fileName = "";

            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return false;
            }

            string path = NormalizeSeparators(rawPath);
            StripExtendedLengthPrefix(ref path);

            int lastSlash = path.LastIndexOf('\\');
            if (lastSlash < 0)
            {
                return false;
            }

            if (lastSlash + 1 >= path.Length)
            {
                return false;
            }

            string parentPath = path.Substring(0, lastSlash);
            if (parentPath.Length == 0)
            {
                return false;
            }

            if (parentPath.Length == 2 && parentPath[1] == ':')
            {
                parentPath += '\\';
            }

            fileName = path.Substring(lastSlash + 1);
            if (fileName.Length == 0 || fileName == "." || fileName == "..")
            {
                return false;
            }

            if (!TryNormalizeDirectoryPath(parentPath, out parentFullPath))
            {
                return false;
            }

            return true;
        }

        private static bool TryNormalizeDirectoryPath(string rawPath, out string normalizedPath)
        {
            normalizedPath = "";

            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return false;
            }

            string path = NormalizeSeparators(rawPath);
            StripExtendedLengthPrefix(ref path);

            if (path.Length == 2 && path[1] == ':')
            {
                normalizedPath = path + '\\';
                return true;
            }

            if (IsDriveRoot(path))
            {
                normalizedPath = path.Substring(0, 2) + '\\';
                return true;
            }

            while (path.Length > 1 && path.EndsWith(@"\") && !IsDriveRoot(path) && !IsUncRoot(path))
            {
                path = path.Substring(0, path.Length - 1);
            }

            if (path.Length == 2 && path[1] == ':')
            {
                normalizedPath = path + '\\';
                return true;
            }

            if (IsDriveRoot(path))
            {
                normalizedPath = path.Substring(0, 2) + '\\';
                return true;
            }

            if (path.Length == 0)
            {
                return false;
            }

            normalizedPath = path;
            return true;
        }

        private static string NormalizeSeparators(string path)
        {
            return path.Replace('/', '\\');
        }

        private static void StripExtendedLengthPrefix(ref string path)
        {
            if (path.StartsWith(@"\\?\"))
            {
                path = path.Substring(4);
            }
        }

        private static bool IsDriveRoot(string path)
        {
            return path.Length == 3 && path[1] == ':' && path[2] == '\\';
        }

        private static bool IsUncRoot(string path)
        {
            if (!path.StartsWith(@"\\"))
            {
                return false;
            }

            string remainder = path.Substring(2).TrimEnd('\\');
            if (remainder.Length == 0)
            {
                return true;
            }

            string[] parts = remainder.Split('\\');
            if (parts.Length != 2)
            {
                return false;
            }

            return parts[0].Length > 0 && parts[1].Length > 0;
        }

        private static bool IsUncServerRoot(string path)
        {
            if (!path.StartsWith(@"\\"))
            {
                return false;
            }

            string remainder = path.Substring(2).TrimEnd('\\');
            if (remainder.Length == 0)
            {
                return true;
            }

            return remainder.IndexOf('\\') < 0;
        }

        private static string GetParentDirectoryPath(string fullPath)
        {
            if (IsDriveRoot(fullPath) || IsUncRoot(fullPath) || IsUncServerRoot(fullPath))
            {
                return null;
            }

            string trimmedPath = fullPath;
            while (trimmedPath.Length > 1 && trimmedPath.EndsWith(@"\"))
            {
                trimmedPath = trimmedPath.Substring(0, trimmedPath.Length - 1);
            }

            int lastSlash = trimmedPath.LastIndexOf('\\');
            if (lastSlash < 0)
            {
                return null;
            }

            if (lastSlash == 0)
            {
                return null;
            }

            if (lastSlash == 2 && trimmedPath[1] == ':')
            {
                return trimmedPath.Substring(0, 3);
            }

            string parentPath = trimmedPath.Substring(0, lastSlash);
            if (parentPath.Length == 2 && parentPath[1] == ':')
            {
                parentPath += '\\';
            }

            string normalizedParent;
            if (TryNormalizeDirectoryPath(parentPath, out normalizedParent))
            {
                return normalizedParent;
            }

            return null;
        }

        private static string GetDirectoryNameForOutput(string fullPath)
        {
            if (IsDriveRoot(fullPath) || IsUncRoot(fullPath))
            {
                return fullPath;
            }

            string trimmedPath = fullPath;
            while (trimmedPath.Length > 1 && trimmedPath.EndsWith(@"\"))
            {
                trimmedPath = trimmedPath.Substring(0, trimmedPath.Length - 1);
            }

            int lastSlash = trimmedPath.LastIndexOf('\\');
            if (lastSlash < 0)
            {
                return trimmedPath;
            }

            return trimmedPath.Substring(lastSlash + 1);
        }

        private static EfuImportResult CreateEmptyResult()
        {
            var result = new EfuImportResult();
            var root = new SnappedFolder("Empty EFU", null, "", 0);
            root.Size = 0;
            root.DeepSize = 0;
            result.Folders.Add(root);
            result.RootFolder = "";
            return result;
        }

        private static void AddWarning(EfuImportResult result, string message)
        {
            result.WarningCount++;
            if (result.Warnings.Count < MaxStoredWarnings)
            {
                result.Warnings.Add(message);
            }
        }
    }
}
