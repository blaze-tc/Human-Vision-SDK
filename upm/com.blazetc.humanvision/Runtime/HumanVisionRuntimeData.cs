using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;
namespace HumanVision
{
    // Data files are declared by the package index, never selected by model name.
    public static class HumanVisionRuntimeData
    {
        private sealed class Index { public string version; public Entry[] files; }
        private sealed class Entry { public string path; public string sha256; }
        public static IEnumerator Prepare(Action<string> ready, Action<string> failed)
        {
            string source = Application.streamingAssetsPath + "/HumanVision/Runtime/";
            Index index;
            string indexJson;
            using (var request = UnityWebRequest.Get(Url(source + "index.json"))) {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success) { failed("Runtime data index missing: " + request.error); yield break; }
                try { indexJson = request.downloadHandler.text; index = ReadIndex(indexJson); }
                catch (Exception e) { failed(e.Message); yield break; }
            }
            string root = Path.Combine(Application.persistentDataPath, "HumanVisionRuntime");
            var entries = new List<Entry>(index.files);
            if (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer) {
                // An installed local Android stage retains its signed index.
                // The desktop overlay owns only its new profile and graph paths.
                string overlay = source + "windows-yolo-index.json";
                if (File.Exists(overlay)) {
                    try {
                        var indexed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var entry in entries) indexed.Add(entry.path, entry.sha256);
                        foreach (var entry in ReadIndex(File.ReadAllText(overlay)).files) {
                            if (indexed.TryGetValue(entry.path, out string existing)) {
                                if (existing != entry.sha256) throw new InvalidDataException("Windows YOLO index conflicts with the runtime index: " + entry.path);
                            } else {
                                entries.Add(entry);
                            }
                        }
                    } catch (Exception e) { failed(e.Message); yield break; }
                }
            }
            // UnityWebRequest 和回调仍由主线程驱动。已缓存模型整批交给一个工作线程，
            // 避免连续命中时协程一帧内扫描所有权重，也避免每个文件切换一次线程。
            var verified = new VerifiedFiles(ReadVersion, Hash);
            var scan = Task.Run(() => {
                var missing = new List<Entry>();
                foreach (var entry in entries) {
                    string path = Path.Combine(root, entry.path);
                    if (verified.Verify(path, entry.sha256)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    missing.Add(entry);
                }
                return missing;
            });
            while (!scan.IsCompleted) yield return null;
            if (scan.IsFaulted) { failed(scan.Exception.GetBaseException().Message); yield break; }

            foreach (var entry in scan.Result) {
                string target = Path.Combine(root, entry.path);
                string temporary = target + ".partial-" + Guid.NewGuid().ToString("N");
                using (var request = UnityWebRequest.Get(Url(source + entry.path))) {
                    request.downloadHandler = new DownloadHandlerFile(temporary) { removeFileOnAbort = true };
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success) {
                        try { File.Delete(temporary); } catch (IOException) { }
                        failed("Runtime data extraction failed: " + entry.path + ": " + request.error);
                        yield break;
                    }
                }
                var install = Task.Run(() => {
                    try { verified.Install(temporary, target, entry.sha256); }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                });
                while (!install.IsCompleted) yield return null;
                if (install.IsFaulted) { failed(install.Exception.GetBaseException().Message); yield break; }
            }
            // 仅发布成功校验的本轮快照。外部运行目录、旧索引和身份不确定的文件不复用。
            try { PublishIndex(root, indexJson); }
            catch (Exception e) { failed("Runtime data index publication failed: " + e.Message); yield break; }
            prepared = verified;
            ready(root);
        }

        private static volatile VerifiedFiles prepared;
        internal static bool Matches(string path, string digest)
        {
            var current = prepared;
            return current == null ? Hash(path) == digest : current.Matches(path, digest);
        }

        // Android NDK sys/stat.h, 64-bit bionic. Only use the common fields on
        // arm64 and x86_64. Never infer identity from length and mtime alone.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit, Size = 128)]
        internal struct FileVersion : IEquatable<FileVersion>
        {
            [System.Runtime.InteropServices.FieldOffset(0)] internal ulong Device;
            [System.Runtime.InteropServices.FieldOffset(8)] internal ulong Inode;
            [System.Runtime.InteropServices.FieldOffset(48)] internal long Size;
            [System.Runtime.InteropServices.FieldOffset(88)] internal long WriteSeconds;
            [System.Runtime.InteropServices.FieldOffset(96)] internal long WriteNanos;
            [System.Runtime.InteropServices.FieldOffset(104)] internal long ChangeSeconds;
            [System.Runtime.InteropServices.FieldOffset(112)] internal long ChangeNanos;
            public bool Equals(FileVersion other) => Device == other.Device && Inode == other.Inode &&
                Size == other.Size && WriteSeconds == other.WriteSeconds && WriteNanos == other.WriteNanos &&
                ChangeSeconds == other.ChangeSeconds && ChangeNanos == other.ChangeNanos;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "stat")]
        private static extern int Stat(string path, out FileVersion info);
#endif
        private static FileVersion? ReadVersion(string path)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try {
                if (IntPtr.Size == 8 && Stat(path, out var info) == 0 && info.Inode != 0 && info.ChangeSeconds > 0)
                    return info;
            } catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
#endif
            return null;
        }

        internal sealed class VerifiedFiles
        {
            private readonly Dictionary<string, (string digest, FileVersion version)> files =
                new Dictionary<string, (string, FileVersion)>(StringComparer.Ordinal);
            private readonly Func<string, FileVersion?> version;
            private readonly Func<string, string> hash;
            internal VerifiedFiles(Func<string, FileVersion?> version, Func<string, string> hash)
            {
                this.version = version;
                this.hash = hash;
            }
            internal bool Verify(string path, string digest)
            {
                path = Path.GetFullPath(path);
                files.Remove(path);
                if (!File.Exists(path)) return false;
                var before = version(path);
                if (hash(path) != digest) return false;
                if (before.HasValue) {
                    var after = version(path);
                    if (!after.HasValue || !before.Value.Equals(after.Value))
                        throw new IOException("Runtime file changed while verifying: " + path);
                    files.Add(path, (digest, after.Value));
                }
                return true;
            }
            internal void Install(string temporary, string target, string digest)
            {
                // Validate the temporary file before replacing a usable model. A same-directory
                // rename changes ctime, so take the new identity only after a successful move.
                temporary = Path.GetFullPath(temporary);
                target = Path.GetFullPath(target);
                if (!Verify(temporary, digest)) throw new InvalidDataException("Runtime data hash mismatch: " + target);
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
                if (!files.TryGetValue(temporary, out var previous)) return;
                files.Remove(temporary);
                var moved = version(target);
                if (moved.HasValue && previous.version.Device == moved.Value.Device &&
                    previous.version.Inode == moved.Value.Inode && previous.version.Size == moved.Value.Size &&
                    previous.version.WriteSeconds == moved.Value.WriteSeconds &&
                    previous.version.WriteNanos == moved.Value.WriteNanos)
                    files[target] = (digest, moved.Value);
                else if (!Verify(target, digest))
                    throw new InvalidDataException("Installed runtime data mismatch: " + target);
            }
            internal bool Matches(string path, string digest)
            {
                path = Path.GetFullPath(path);
                if (!File.Exists(path)) return false;
                if (files.TryGetValue(path, out var file) && file.digest == digest) {
                    var current = version(path);
                    if (current.HasValue && current.Value.Equals(file.version)) return true;
                }
                return hash(path) == digest;
            }
        }
        private static Index ReadIndex(string json)
        {
            var value = HumanVisionConfigurationJson.Object(HumanVisionConfigurationJson.Parse(json));
            var version = HumanVisionConfigurationJson.Text(value, "version");
            var rows = HumanVisionConfigurationJson.Array(HumanVisionConfigurationJson.Field(value, "files"));
            if (string.IsNullOrWhiteSpace(version) || rows.Count == 0) throw new InvalidDataException("Invalid runtime data index.");
            var entries = new List<Entry>(); var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in rows)
            {
                var row = HumanVisionConfigurationJson.Object(item); HumanVisionConfigurationJson.Keys(row, "path", "sha256");
                var path = HumanVisionConfigurationJson.Text(row, "path"); var hash = HumanVisionConfigurationJson.Text(row, "sha256");
                if (string.IsNullOrEmpty(path) || path.StartsWith("/") || path.Contains("..") || path.Contains(":") || path.Contains("\\") || path == "index.json" || Array.Exists(path.Split('/'), part => part == "" || part == ".") ||
                    !System.Text.RegularExpressions.Regex.IsMatch(hash, "^[a-f0-9]{64}$") || !paths.Add(path)) throw new InvalidDataException("Unsafe/duplicate runtime data index entry.");
                entries.Add(new Entry { path = path, sha256 = hash });
            }
            return new Index { version = version, files = entries.ToArray() };
        }
        private static void PublishIndex(string root, string json)
        {
            Directory.CreateDirectory(root);
            string target = Path.Combine(root, "index.json"), temporary = target + ".pending-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, json, new System.Text.UTF8Encoding(false));
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        private static string Url(string path) => path.Contains("://") ? path : new Uri(path).AbsoluteUri;
        private static string Hash(string path)
        { using (var file = File.OpenRead(path)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
    }
}
