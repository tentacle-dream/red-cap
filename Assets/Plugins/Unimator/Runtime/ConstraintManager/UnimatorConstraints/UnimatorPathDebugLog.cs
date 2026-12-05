#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    public enum UnimatorDebugLogMode
    {
        Off = 0,
        On = 1,
        Stopped = 2
    }

    public sealed class UnimatorDebugLogInfo
    {
        public string Id { get; internal set; }
        public string DisplayName { get; internal set; }
        public string FilePath { get; internal set; }
        public bool Exists { get; internal set; }
        public bool Active { get; internal set; }
        public long SizeBytes { get; internal set; }
        public DateTime LastWriteUtc { get; internal set; }
    }

    public sealed class UnimatorDebugLogChannel
    {
        internal UnimatorDebugLogChannel(string id, string displayName, string fileName)
        {
            Id = id;
            DisplayName = displayName;
            FileName = fileName;
        }

        public string Id { get; }
        public string DisplayName { get; }
        internal string FileName { get; }

        public bool CanWrite => UnimatorDebugLogService.CanWrite;
        public string FilePath => UnimatorDebugLogService.GetFilePath(this);

        public void Start(string sessionName, string details = null)
        {
            UnimatorDebugLogService.StartSession(this, sessionName, details);
        }

        public void Stop(string reason = null)
        {
            UnimatorDebugLogService.StopSession(this, reason);
        }

        public void Write(string eventName, string details = null)
        {
            UnimatorDebugLogService.Write(this, eventName, details);
        }

        public void WriteInstant(string eventName, string details = null)
        {
            UnimatorDebugLogService.WriteInstant(this, eventName, details);
        }

        public void Clear()
        {
            UnimatorDebugLogService.Clear(this);
        }

        public void RevealInExplorer()
        {
            UnimatorDebugLogService.RevealInExplorer(this);
        }

        public void CopyPath()
        {
            EditorGUIUtility.systemCopyBuffer = FilePath ?? string.Empty;
        }
    }

    [InitializeOnLoad]
#if UNITY_6000_5_OR_NEWER
    // Log sessions, preferences and subscribers persist until explicit shutdown or assembly reload
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class UnimatorDebugLogService
    {
        private sealed class ChannelState
        {
            public UnimatorDebugLogChannel Channel;
            public UnimatorCompressedLogWriter Writer;
            public bool SessionActive;
            public string SessionName;
            public DateTime LastWriteUtc;
        }

        private static readonly Dictionary<string, ChannelState> s_States = new Dictionary<string, ChannelState>(StringComparer.Ordinal);
        private static readonly object s_Gate = new object();

        private const string kModePrefKey = "Unimator.DebugLogs.Mode";
        private const string kRootFolderName = "UnimatorDebugLogs";

        private static UnimatorDebugLogMode s_Mode;

        public static event Action Changed;

        static UnimatorDebugLogService()
        {
            s_Mode = (UnimatorDebugLogMode)EditorPrefs.GetInt(kModePrefKey, (int)UnimatorDebugLogMode.Off);
            EditorApplication.update += Update;
            EditorApplication.quitting += Shutdown;
            AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
        }

        public static UnimatorDebugLogMode Mode => s_Mode;
        public static bool CanWrite => s_Mode == UnimatorDebugLogMode.On;

        public static string RootFolder
        {
            get
            {
                string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Directory.GetCurrentDirectory();
                return Path.Combine(projectRoot, "Library", kRootFolderName);
            }
        }

        public static UnimatorDebugLogChannel RegisterChannel(string id, string displayName, string fileName = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Channel id is required.", nameof(id));

            string normalizedFileName = string.IsNullOrWhiteSpace(fileName)
                ? SanitizeFileName(id) + ".udbg"
                : fileName;

            lock (s_Gate)
            {
                if (s_States.TryGetValue(id, out ChannelState existing))
                    return existing.Channel;

                var channel = new UnimatorDebugLogChannel(id, displayName ?? id, normalizedFileName);
                s_States.Add(id, new ChannelState { Channel = channel });
                return channel;
            }
        }

        public static UnimatorDebugLogChannel GetChannel(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            lock (s_Gate)
            {
                return s_States.TryGetValue(id, out ChannelState state) ? state.Channel : null;
            }
        }

        public static List<UnimatorDebugLogInfo> GetSnapshot()
        {
            var result = new List<UnimatorDebugLogInfo>();
            lock (s_Gate)
            {
                foreach (ChannelState state in s_States.Values)
                {
                    string filePath = GetFilePath(state.Channel);
                    bool exists = File.Exists(filePath);
                    long sizeBytes = 0L;
                    DateTime lastWriteUtc = state.LastWriteUtc;
                    if (exists)
                    {
                        var fileInfo = new FileInfo(filePath);
                        sizeBytes = fileInfo.Length;
                        lastWriteUtc = fileInfo.LastWriteTimeUtc;
                    }

                    result.Add(new UnimatorDebugLogInfo
                    {
                        Id = state.Channel.Id,
                        DisplayName = state.Channel.DisplayName,
                        FilePath = filePath,
                        Exists = exists,
                        Active = state.SessionActive,
                        SizeBytes = sizeBytes,
                        LastWriteUtc = lastWriteUtc
                    });
                }
            }

            result.Sort((a, b) => string.CompareOrdinal(a.DisplayName, b.DisplayName));
            return result;
        }

        public static string GetFilePath(UnimatorDebugLogChannel channel)
        {
            if (channel == null)
                return string.Empty;

            return Path.Combine(RootFolder, channel.FileName);
        }

        public static void SetMode(UnimatorDebugLogMode mode)
        {
            if (s_Mode == mode)
                return;

            if (mode != UnimatorDebugLogMode.On)
                StopAllSessions();

            s_Mode = mode;
            EditorPrefs.SetInt(kModePrefKey, (int)mode);
            RaiseChanged();
        }

        public static void BeginCapture()
        {
            ClearAll();
            SetMode(UnimatorDebugLogMode.On);
        }

        public static void ClearAll()
        {
            lock (s_Gate)
            {
                foreach (ChannelState state in s_States.Values)
                    ClearLocked(state);
            }

            RaiseChanged();
        }

        public static void Clear(UnimatorDebugLogChannel channel)
        {
            if (channel == null)
                return;

            lock (s_Gate)
            {
                if (!s_States.TryGetValue(channel.Id, out ChannelState state))
                    return;

                ClearLocked(state);
            }

            RaiseChanged();
        }

        public static void RevealInExplorer(UnimatorDebugLogChannel channel)
        {
            string filePath = GetFilePath(channel);
            string rootFolder = RootFolder;
            if (!Directory.Exists(rootFolder))
                Directory.CreateDirectory(rootFolder);

            if (File.Exists(filePath))
                EditorUtility.RevealInFinder(filePath);
            else
                EditorUtility.RevealInFinder(rootFolder);
        }

        public static void StartSession(UnimatorDebugLogChannel channel, string sessionName, string details = null)
        {
            if (channel == null || !CanWrite)
                return;

            lock (s_Gate)
            {
                if (!s_States.TryGetValue(channel.Id, out ChannelState state))
                    return;

                EnsureWriter(state);
                if (state.SessionActive)
                    WriteLocked(state, 'X', state.SessionName ?? "Session", "restart");

                state.SessionActive = true;
                state.SessionName = string.IsNullOrWhiteSpace(sessionName) ? "Session" : sessionName;
                WriteLocked(state, 'S', state.SessionName, details);
            }

            RaiseChanged();
        }

        public static void StopSession(UnimatorDebugLogChannel channel, string reason = null)
        {
            if (channel == null)
                return;

            bool changed = false;
            lock (s_Gate)
            {
                if (!s_States.TryGetValue(channel.Id, out ChannelState state))
                    return;

                if (state.SessionActive)
                {
                    EnsureWriter(state);
                    WriteLocked(state, 'X', state.SessionName ?? "Session", reason);
                    state.SessionActive = false;
                    state.SessionName = null;
                    state.Writer?.Flush(force: true);
                    changed = true;
                }
            }

            if (changed)
                RaiseChanged();
        }

        public static void Write(UnimatorDebugLogChannel channel, string eventName, string details = null)
        {
            if (channel == null || !CanWrite)
                return;

            lock (s_Gate)
            {
                if (!s_States.TryGetValue(channel.Id, out ChannelState state) || !state.SessionActive)
                    return;

                EnsureWriter(state);
                WriteLocked(state, 'E', eventName, details);
            }
        }

        public static void WriteInstant(UnimatorDebugLogChannel channel, string eventName, string details = null)
        {
            if (channel == null || !CanWrite)
                return;

            lock (s_Gate)
            {
                if (!s_States.TryGetValue(channel.Id, out ChannelState state))
                    return;

                EnsureWriter(state);
                WriteLocked(state, 'E', eventName, details);
            }
        }

        public static List<string> ReadLines(UnimatorDebugLogChannel channel, int maxLines = 1024)
        {
            return UnimatorCompressedLogReader.ReadLines(GetFilePath(channel), maxLines);
        }

        private static void Update()
        {
            lock (s_Gate)
            {
                foreach (ChannelState state in s_States.Values)
                    state.Writer?.Flush(force: false);
            }
        }

        private static void Shutdown()
        {
            StopAllSessions();
        }

        private static void StopAllSessions()
        {
            lock (s_Gate)
            {
                foreach (ChannelState state in s_States.Values)
                {
                    if (state.SessionActive)
                    {
                        EnsureWriter(state);
                        WriteLocked(state, 'X', state.SessionName ?? "Session", "global-stop");
                        state.SessionActive = false;
                        state.SessionName = null;
                    }

                    if (state.Writer != null)
                    {
                        state.Writer.Dispose();
                        state.Writer = null;
                    }
                }
            }
        }

        private static void EnsureWriter(ChannelState state)
        {
            if (state.Writer != null)
                return;

            state.Writer = new UnimatorCompressedLogWriter(GetFilePath(state.Channel));
        }

        private static void ClearLocked(ChannelState state)
        {
            state.SessionActive = false;
            state.SessionName = null;

            if (state.Writer != null)
            {
                state.Writer.Dispose();
                state.Writer = null;
            }

            string filePath = GetFilePath(state.Channel);
            if (File.Exists(filePath))
                File.Delete(filePath);
        }

        private static void WriteLocked(ChannelState state, char kind, string name, string details)
        {
            state.Writer.Append(FormatLine(kind, name, details));
            state.LastWriteUtc = DateTime.UtcNow;
        }

        private static string FormatLine(char kind, string name, string details)
        {
            int frame = Time.frameCount;
            long ms = (long)Math.Max(0d, EditorApplication.timeSinceStartup * 1000d);
            string safeName = SanitizeText(name);
            string safeDetails = SanitizeText(details);

            if (string.IsNullOrEmpty(safeDetails))
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}\t{1}\t{2}\t{3}\n",
                    kind,
                    frame,
                    ms,
                    safeName);
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}\t{1}\t{2}\t{3}\t{4}\n",
                kind,
                frame,
                ms,
                safeName,
                safeDetails);
        }

        private static string SanitizeText(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            return value
                .Replace('\r', ' ')
                .Replace('\n', ' ')
                .Replace('\t', ' ');
        }

        private static string SanitizeFileName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "debug";

            var builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                    builder.Append(c);
                else
                    builder.Append('_');
            }

            return builder.ToString();
        }

        private static void RaiseChanged()
        {
            Changed?.Invoke();
        }
    }

    internal sealed class UnimatorCompressedLogWriter : IDisposable
    {
        private static readonly byte[] s_Header = Encoding.ASCII.GetBytes("UDBG1");

        private readonly string _filePath;
        private readonly StringBuilder _buffer = new StringBuilder(8192);
        private FileStream _stream;
        private long _lastFlushTicks;

        internal UnimatorCompressedLogWriter(string filePath)
        {
            _filePath = filePath;
        }

        internal void Append(string line)
        {
            if (string.IsNullOrEmpty(line))
                return;

            _buffer.Append(line);
            if (_buffer.Length >= 4096)
                Flush(force: true);
        }

        internal void Flush(bool force)
        {
            if (_buffer.Length == 0)
                return;

            long nowTicks = DateTime.UtcNow.Ticks;
            if (!force && nowTicks - _lastFlushTicks < TimeSpan.FromSeconds(0.75).Ticks)
                return;

            byte[] rawBytes = Encoding.UTF8.GetBytes(_buffer.ToString());
            _buffer.Length = 0;
            byte[] compressedBytes = Compress(rawBytes);

            EnsureStream();
            WriteInt(rawBytes.Length);
            WriteInt(compressedBytes.Length);
            _stream.Write(compressedBytes, 0, compressedBytes.Length);
            _stream.Flush();
            _lastFlushTicks = nowTicks;
        }

        public void Dispose()
        {
            Flush(force: true);
            if (_stream != null)
            {
                _stream.Dispose();
                _stream = null;
            }
        }

        private void EnsureStream()
        {
            if (_stream != null)
                return;

            string directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            _stream = new FileStream(_filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            if (_stream.Length == 0)
            {
                _stream.Write(s_Header, 0, s_Header.Length);
            }
            else
            {
                _stream.Position = 0;
                byte[] existingHeader = new byte[s_Header.Length];
                int read = _stream.Read(existingHeader, 0, existingHeader.Length);
                bool headerMismatch = read != s_Header.Length;
                for (int i = 0; i < read && !headerMismatch; i++)
                {
                    if (existingHeader[i] != s_Header[i])
                        headerMismatch = true;
                }

                if (headerMismatch)
                {
                    _stream.SetLength(0);
                    _stream.Write(s_Header, 0, s_Header.Length);
                }
            }

            _stream.Seek(0, SeekOrigin.End);
        }

        private void WriteInt(int value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            _stream.Write(bytes, 0, bytes.Length);
        }

        private static byte[] Compress(byte[] source)
        {
            using (var output = new MemoryStream())
            {
                using (var deflate = new DeflateStream(output, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
                    deflate.Write(source, 0, source.Length);

                return output.ToArray();
            }
        }
    }

    internal static class UnimatorCompressedLogReader
    {
        private static readonly byte[] s_Header = Encoding.ASCII.GetBytes("UDBG1");

        internal static List<string> ReadLines(string filePath, int maxLines)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath) || maxLines <= 0)
                return result;

            try
            {
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (!HasValidHeader(stream))
                        return result;

                    while (stream.Position + 8 <= stream.Length && result.Count < maxLines)
                    {
                        int rawLength = ReadInt(stream);
                        int compressedLength = ReadInt(stream);
                        if (rawLength <= 0 || compressedLength <= 0 || stream.Position + compressedLength > stream.Length)
                            break;

                        byte[] compressed = new byte[compressedLength];
                        int read = stream.Read(compressed, 0, compressed.Length);
                        if (read != compressedLength)
                            break;

                        string text = Decompress(compressed, rawLength);
                        if (string.IsNullOrEmpty(text))
                            continue;

                        string[] lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int i = 0; i < lines.Length && result.Count < maxLines; i++)
                            result.Add(lines[i]);
                    }
                }
            }
            catch
            {
                result.Clear();
            }

            return result;
        }

        private static bool HasValidHeader(Stream stream)
        {
            byte[] header = new byte[s_Header.Length];
            int read = stream.Read(header, 0, header.Length);
            if (read != s_Header.Length)
                return false;

            for (int i = 0; i < header.Length; i++)
            {
                if (header[i] != s_Header[i])
                    return false;
            }

            return true;
        }

        private static int ReadInt(Stream stream)
        {
            byte[] bytes = new byte[4];
            int read = stream.Read(bytes, 0, bytes.Length);
            return read == bytes.Length ? BitConverter.ToInt32(bytes, 0) : 0;
        }

        private static string Decompress(byte[] compressed, int rawLength)
        {
            using (var input = new MemoryStream(compressed))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream(rawLength))
            {
                deflate.CopyTo(output);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }
    }

    public static class UnimatorPathDebugLog
    {
        public static bool Enabled => false;

        public static string GetFilePath()
        {
            return string.Empty;
        }

        public static void Write(string message, UnityEngine.Object context = null)
        {
        }

        public static void Clear()
        {
        }

        public static void RevealInFileExplorer()
        {
        }
    }
}
#endif
