using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PCResourceManager.Models;
namespace PCResourceManager.Services
{
    public class ProtectionService
    {
        private readonly List<FileStream> _lockedFiles = new();
        private readonly SettingsRepository _repo;
        private List<ProtectedItem> _protected;
        private static readonly string[] SystemRoots =
        {
            @"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)",
            @"C:\ProgramData", Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        };
        public ProtectionService(SettingsRepository repo)
        {
            _repo = repo;
            _protected = _repo.LoadProtected();
            LockAllProtectedFiles();
        }
        private void LockAllProtectedFiles()
        {
            foreach (var item in _protected.Where(p => !p.IsFolder && File.Exists(p.Path)))
            {
                try
                {
                    var stream = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    _lockedFiles.Add(stream);
                }
                catch { }
            }
        }
        public void UnlockAll()
        {
            foreach (var stream in _lockedFiles)
            {
                try { stream.Close(); stream.Dispose(); } catch { }
            }
            _lockedFiles.Clear();
            foreach (var item in _protected)
            {
                try
                {
                    if (item.IsFolder && Directory.Exists(item.Path))
                        UnlockFolderAttributes(item.Path);
                    else if (File.Exists(item.Path))
                    {
                        var attrs = File.GetAttributes(item.Path);
                        File.SetAttributes(item.Path, attrs & ~FileAttributes.ReadOnly & ~FileAttributes.System);
                    }
                }
                catch { }
            }
        }
        private void UnlockFolderAttributes(string folderPath)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories))
                {
                    var attrs = File.GetAttributes(file);
                    File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly & ~FileAttributes.System);
                }
                var dirInfo = new DirectoryInfo(folderPath);
                if (dirInfo.Exists)
                {
                    var attrs = dirInfo.Attributes;
                    dirInfo.Attributes = attrs & ~FileAttributes.ReadOnly & ~FileAttributes.System;
                }
            }
            catch { }
        }
        public bool IsProtected(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            var full = Path.GetFullPath(path);
            return _protected.Any(p =>
                p.IsFolder
                    ? full.StartsWith(p.Path, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(full, p.Path, StringComparison.OrdinalIgnoreCase));
        }
        public bool IsSystemPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            var full = Path.GetFullPath(path);
            return SystemRoots.Any(r => !string.IsNullOrEmpty(r) &&
                full.StartsWith(r, StringComparison.OrdinalIgnoreCase));
        }
        private void LockFile(string path)
        {
            try
            {
                var attributes = File.GetAttributes(path);
                File.SetAttributes(path, attributes | FileAttributes.ReadOnly | FileAttributes.System);
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                _lockedFiles.Add(stream);
            }
            catch { }
        }
        private void LockFolder(string folderPath)
        {
            try
            {
                int count = 0;
                foreach (var file in Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories))
                {
                    if (count++ > 5000) break;
                    LockFile(file);
                }
                var dirInfo = new DirectoryInfo(folderPath);
                var attrs = dirInfo.Attributes;
                dirInfo.Attributes = attrs | FileAttributes.ReadOnly | FileAttributes.System;
            }
            catch { }
        }
        public void Protect(string path, bool isFolder)
        {
            if (IsProtected(path)) return;
            string fullPath = Path.GetFullPath(path);
            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            if (fullPath.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase) ||
                fullPath.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Запрещено защищать файлы самой программы!", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _protected.Add(new ProtectedItem { Path = fullPath, IsFolder = isFolder });
            _repo.SaveProtected(_protected);
            try
            {
                if (isFolder && Directory.Exists(fullPath))
                {
                    LockFolder(fullPath);
                }
                else if (File.Exists(fullPath))
                {
                    LockFile(fullPath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось заблокировать: {ex.Message}");
            }
        }
        public void Unprotect(string path)
        {
            string fullPath = Path.GetFullPath(path);
            _protected.RemoveAll(p => string.Equals(p.Path, fullPath, StringComparison.OrdinalIgnoreCase));
            _repo.SaveProtected(_protected);
            try
            {
                if (Directory.Exists(fullPath))
                {
                    UnlockFolder(fullPath);
                }
                else if (File.Exists(fullPath))
                {
                    UnlockFile(fullPath);
                }
            }
            catch { }
        }
        private void UnlockFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var attributes = File.GetAttributes(path);
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly & ~FileAttributes.System);
                }
                var streamToRemove = _lockedFiles.FirstOrDefault(s => s.Name.Equals(path, StringComparison.OrdinalIgnoreCase));
                if (streamToRemove != null)
                {
                    streamToRemove.Close();
                    streamToRemove.Dispose();
                    _lockedFiles.Remove(streamToRemove);
                }
            }
            catch { }
        }
        private void UnlockFolder(string folderPath)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories))
                {
                    UnlockFile(file);
                }
                var dirInfo = new DirectoryInfo(folderPath);
                if (dirInfo.Exists)
                {
                    var attrs = dirInfo.Attributes;
                    dirInfo.Attributes = attrs & ~FileAttributes.ReadOnly & ~FileAttributes.System;
                }
            }
            catch { }
        }
        public IReadOnlyList<ProtectedItem> All => _protected;
        public bool CanDelete(FileInfoModel f)
        {
            if (f.IsProtected) return false;
            if (IsProtected(f.FullPath)) return false;
            if (IsSystemPath(f.FullPath)) return false;
            return true;
        }
    }
}