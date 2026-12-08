using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("vivo Office Kit — English Edition Setup by X APPs")]
[assembly: AssemblyDescription("100% English Localization Installer for vivo Office Kit & Remote PC by X APPs")]
[assembly: AssemblyCompany("X APPs (github.com/xApps-lk)")]
[assembly: AssemblyProduct("vivo Office Kit English Edition by X APPs")]
[assembly: AssemblyCopyright("Copyright © 2026 X APPs")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace XAppsVivoEnglishSetup
{
    // =========================================================================
    // 1. Built-in Windows 10/11 WinSQLite3 P/Invoke (Zero external DLLs needed)
    // =========================================================================
    internal static class WinSqlite3
    {
        [DllImport("winsqlite3.dll", EntryPoint = "sqlite3_open", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open(byte[] filenameUtf8, out IntPtr db);

        [DllImport("winsqlite3.dll", EntryPoint = "sqlite3_exec", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sqlUtf8, IntPtr callback, IntPtr arg, out IntPtr errMsg);

        [DllImport("winsqlite3.dll", EntryPoint = "sqlite3_close", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        private static byte[] ToUtf8NullTerm(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            byte[] res = new byte[b.Length + 1];
            Buffer.BlockCopy(b, 0, res, 0, b.Length);
            return res;
        }

        public static bool ExecuteSql(string dbPath, string sql)
        {
            if (!File.Exists(dbPath)) return false;
            IntPtr db = IntPtr.Zero;
            try
            {
                int rc = sqlite3_open(ToUtf8NullTerm(dbPath), out db);
                if (rc != 0 || db == IntPtr.Zero) return false;
                IntPtr err;
                rc = sqlite3_exec(db, ToUtf8NullTerm(sql), IntPtr.Zero, IntPtr.Zero, out err);
                return rc == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (db != IntPtr.Zero)
                {
                    try { sqlite3_close(db); } catch { }
                }
            }
        }
    }

    // =========================================================================
    // 2. Fast Dedicated Electron ASAR Header JSON Parser & Serializer
    // =========================================================================
    internal sealed class AsarIntegrity
    {
        public string Algorithm = "SHA256";
        public string Hash = "";
        public int BlockSize = 4194304;
        public List<string> Blocks = new List<string>();
    }

    internal sealed class AsarNode
    {
        public Dictionary<string, AsarNode> Files; // non-null if directory
        public long Size;
        public string Offset;
        public bool Unpacked;
        public bool Executable;
        public AsarIntegrity Integrity;
        public bool IsNewAddition;
    }

    internal static class AsarJson
    {
        public static AsarNode Parse(string json)
        {
            int idx = 0;
            return ParseNode(json, ref idx);
        }

        private static void SkipWs(string s, ref int i)
        {
            int n = s.Length;
            while (i < n)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') i++;
                else break;
            }
        }

        private static string ParseString(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (s[i] != '"') throw new FormatException("Expected '\"' at " + i);
            i++;
            int start = i;
            bool hasEsc = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\') { hasEsc = true; i += 2; continue; }
                if (c == '"') break;
                i++;
            }
            if (!hasEsc)
            {
                string fast = s.Substring(start, i - start);
                i++;
                return fast;
            }
            StringBuilder sb = new StringBuilder(i - start);
            int j = start;
            while (j < i)
            {
                char c = s[j++];
                if (c == '\\' && j <= i)
                {
                    char esc = s[j++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            string hex = s.Substring(j, 4);
                            sb.Append((char)Convert.ToInt32(hex, 16));
                            j += 4;
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else sb.Append(c);
            }
            i++; // closing quote
            return sb.ToString();
        }

        private static long ParseLong(string s, ref int i)
        {
            SkipWs(s, ref i);
            int st = i;
            if (i < s.Length && s[i] == '-') i++;
            while (i < s.Length && char.IsDigit(s[i])) i++;
            return long.Parse(s.Substring(st, i - st));
        }

        private static bool ParseBool(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (s.Substring(i, 4) == "true") { i += 4; return true; }
            if (s.Substring(i, 5) == "false") { i += 5; return false; }
            throw new FormatException("Expected boolean at " + i);
        }

        private static void SkipValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            char c = s[i];
            if (c == '"') { ParseString(s, ref i); }
            else if (c == '{')
            {
                i++;
                SkipWs(s, ref i);
                if (s[i] == '}') { i++; return; }
                while (true)
                {
                    ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (s[i] == ':') i++;
                    SkipValue(s, ref i);
                    SkipWs(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; break; }
                }
            }
            else if (c == '[')
            {
                i++;
                SkipWs(s, ref i);
                if (s[i] == ']') { i++; return; }
                while (true)
                {
                    SkipValue(s, ref i);
                    SkipWs(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; break; }
                }
            }
            else
            {
                while (i < s.Length && ",}] \t\r\n".IndexOf(s[i]) < 0) i++;
            }
        }

        private static AsarIntegrity ParseIntegrity(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (s[i] != '{') throw new FormatException("Expected '{' for integrity");
            i++;
            AsarIntegrity integ = new AsarIntegrity();
            SkipWs(s, ref i);
            if (s[i] == '}') { i++; return integ; }
            while (true)
            {
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (s[i] == ':') i++;
                if (key == "algorithm") integ.Algorithm = ParseString(s, ref i);
                else if (key == "hash") integ.Hash = ParseString(s, ref i);
                else if (key == "blockSize") integ.BlockSize = (int)ParseLong(s, ref i);
                else if (key == "blocks")
                {
                    SkipWs(s, ref i);
                    i++; // '['
                    SkipWs(s, ref i);
                    if (s[i] == ']') i++;
                    else
                    {
                        while (true)
                        {
                            integ.Blocks.Add(ParseString(s, ref i));
                            SkipWs(s, ref i);
                            if (s[i] == ',') { i++; continue; }
                            if (s[i] == ']') { i++; break; }
                        }
                    }
                }
                else SkipValue(s, ref i);

                SkipWs(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; break; }
            }
            return integ;
        }

        private static AsarNode ParseNode(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (s[i] != '{') throw new FormatException("Expected '{' at " + i);
            i++;
            AsarNode node = new AsarNode();
            SkipWs(s, ref i);
            if (s[i] == '}') { i++; return node; }
            while (true)
            {
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (s[i] == ':') i++;
                if (key == "files")
                {
                    node.Files = new Dictionary<string, AsarNode>(StringComparer.Ordinal);
                    SkipWs(s, ref i);
                    i++; // '{'
                    SkipWs(s, ref i);
                    if (s[i] == '}') i++;
                    else
                    {
                        while (true)
                        {
                            string childName = ParseString(s, ref i);
                            SkipWs(s, ref i);
                            if (s[i] == ':') i++;
                            AsarNode child = ParseNode(s, ref i);
                            node.Files[childName] = child;
                            SkipWs(s, ref i);
                            if (s[i] == ',') { i++; continue; }
                            if (s[i] == '}') { i++; break; }
                        }
                    }
                }
                else if (key == "size") node.Size = ParseLong(s, ref i);
                else if (key == "offset") node.Offset = ParseString(s, ref i);
                else if (key == "unpacked") node.Unpacked = ParseBool(s, ref i);
                else if (key == "executable") node.Executable = ParseBool(s, ref i);
                else if (key == "integrity") node.Integrity = ParseIntegrity(s, ref i);
                else SkipValue(s, ref i);

                SkipWs(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; break; }
            }
            return node;
        }

        public static string Serialize(AsarNode root)
        {
            StringBuilder sb = new StringBuilder(1024 * 1024);
            WriteNode(sb, root);
            return sb.ToString();
        }

        private static void WriteEscapedString(StringBuilder sb, string val)
        {
            sb.Append('"');
            for (int i = 0; i < val.Length; i++)
            {
                char c = val[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private static void WriteNode(StringBuilder sb, AsarNode n)
        {
            sb.Append('{');
            if (n.Files != null)
            {
                sb.Append("\"files\":{");
                bool first = true;
                foreach (KeyValuePair<string, AsarNode> kv in n.Files)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteEscapedString(sb, kv.Key);
                    sb.Append(':');
                    WriteNode(sb, kv.Value);
                }
                sb.Append('}');
            }
            else
            {
                sb.Append("\"size\":");
                sb.Append(n.Size);
                if (n.Unpacked)
                {
                    sb.Append(",\"unpacked\":true");
                }
                else
                {
                    sb.Append(",\"offset\":\"");
                    sb.Append(n.Offset);
                    sb.Append('"');
                }
                if (n.Executable)
                {
                    sb.Append(",\"executable\":true");
                }
                if (n.Integrity != null)
                {
                    sb.Append(",\"integrity\":{\"algorithm\":");
                    WriteEscapedString(sb, n.Integrity.Algorithm);
                    sb.Append(",\"hash\":");
                    WriteEscapedString(sb, n.Integrity.Hash);
                    sb.Append(",\"blockSize\":");
                    sb.Append(n.Integrity.BlockSize);
                    sb.Append(",\"blocks\":[");
                    for (int b = 0; b < n.Integrity.Blocks.Count; b++)
                    {
                        if (b > 0) sb.Append(',');
                        WriteEscapedString(sb, n.Integrity.Blocks[b]);
                    }
                    sb.Append("]}");
                }
            }
            sb.Append('}');
        }
    }

    // =========================================================================
    // 3. PatchPack Engine (XAP1 Decoder + ASAR Integrity Rebuilder + AppData)
    // =========================================================================
    internal sealed class PatchRecord
    {
        public byte TargetType;
        public string Path;
        public byte[] ExpectedSha256;
        public byte[] Ops;
    }

    internal static class PatchEngine
    {
        private const int BLOCK_SIZE = 4 * 1024 * 1024;

        private static readonly string[] VivoProcessNames = new string[]
        {
            "pcsuite", "vivo远控PC", "vivoBackup", "vivoSyncService",
            "vivoesService_x64", "pc_toast", "ConnectStatus", "VivoExtScreen",
            "ProgressBar3", "vivoScreen"
        };

        public static string AutoDetectInstallDir()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files (x86)\pcsuite",
                @"C:\Program Files\pcsuite",
                @"D:\Program Files (x86)\pcsuite",
                @"D:\Program Files\pcsuite",
                @"D:\pcsuite"
            };
            foreach (string c in candidates)
            {
                if (IsValidPcsuiteDir(c)) return c;
            }

            // Check Windows Registry Uninstall entries
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            string[] subKeys = new string[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            foreach (RegistryKey rk in roots)
            {
                foreach (string sk in subKeys)
                {
                    try
                    {
                        using (RegistryKey uk = rk.OpenSubKey(sk))
                        {
                            if (uk == null) continue;
                            foreach (string name in uk.GetSubKeyNames())
                            {
                                using (RegistryKey item = uk.OpenSubKey(name))
                                {
                                    if (item == null) continue;
                                    string loc = Convert.ToString(item.GetValue("InstallLocation") ?? "");
                                    if (IsValidPcsuiteDir(loc)) return loc;
                                    string ico = Convert.ToString(item.GetValue("DisplayIcon") ?? "").Trim('"');
                                    if (ico.IndexOf("pcsuite", StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        string dir = Path.GetDirectoryName(ico);
                                        if (IsValidPcsuiteDir(dir)) return dir;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            return @"C:\Program Files (x86)\pcsuite";
        }

        public static bool IsValidPcsuiteDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            return File.Exists(Path.Combine(dir, "pcsuite.exe")) &&
                   File.Exists(Path.Combine(dir, @"resources\app.asar"));
        }

        public static bool HasBackups(string dir)
        {
            if (!IsValidPcsuiteDir(dir)) return false;
            return File.Exists(Path.Combine(dir, @"resources\app.asar.bak"));
        }

        public static List<PatchRecord> LoadEmbeddedPatchPack()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream res = asm.GetManifestResourceStream("xapps_patchpack.gz");
            if (res == null)
                throw new InvalidOperationException("Embedded resource 'xapps_patchpack.gz' not found.");

            using (res)
            using (GZipStream gz = new GZipStream(res, CompressionMode.Decompress))
            using (MemoryStream ms = new MemoryStream())
            {
                gz.CopyTo(ms);
                byte[] buf = ms.ToArray();
                if (buf.Length < 8 || buf[0] != (byte)'X' || buf[1] != (byte)'A' || buf[2] != (byte)'P' || buf[3] != (byte)'1')
                    throw new InvalidDataException("Invalid XAP1 patchpack header.");

                uint count = BitConverter.ToUInt32(buf, 4);
                int pos = 8;
                List<PatchRecord> list = new List<PatchRecord>((int)count);
                for (uint idx = 0; idx < count; idx++)
                {
                    PatchRecord rec = new PatchRecord();
                    rec.TargetType = buf[pos++];
                    ushort plen = BitConverter.ToUInt16(buf, pos);
                    pos += 2;
                    rec.Path = Encoding.UTF8.GetString(buf, pos, plen);
                    pos += plen;
                    rec.ExpectedSha256 = new byte[32];
                    Buffer.BlockCopy(buf, pos, rec.ExpectedSha256, 0, 32);
                    pos += 32;
                    uint olen = BitConverter.ToUInt32(buf, pos);
                    pos += 4;
                    rec.Ops = new byte[olen];
                    Buffer.BlockCopy(buf, pos, rec.Ops, 0, (int)olen);
                    pos += (int)olen;
                    list.Add(rec);
                }
                return list;
            }
        }

        public static byte[] ApplyFastDelta(byte[] oldBytes, byte[] ops)
        {
            using (MemoryStream outMs = new MemoryStream(oldBytes.Length + 4096))
            {
                int i = 0;
                int n = ops.Length;
                while (i < n)
                {
                    byte op = ops[i++];
                    if (op == 0)
                    {
                        uint off = BitConverter.ToUInt32(ops, i);
                        uint len = BitConverter.ToUInt32(ops, i + 4);
                        i += 8;
                        if ((ulong)off + (ulong)len > (ulong)oldBytes.Length)
                            throw new InvalidDataException("Delta COPY out of bounds (version mismatch).");
                        outMs.Write(oldBytes, (int)off, (int)len);
                    }
                    else if (op == 1)
                    {
                        uint len = BitConverter.ToUInt32(ops, i);
                        i += 4;
                        outMs.Write(ops, i, (int)len);
                        i += (int)len;
                    }
                    else
                    {
                        throw new InvalidDataException("Unknown delta opcode: " + op);
                    }
                }
                return outMs.ToArray();
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        private static string HexLower(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
                sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }

        private static AsarIntegrity ComputeAsarIntegrity(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                AsarIntegrity integ = new AsarIntegrity();
                integ.Algorithm = "SHA256";
                integ.BlockSize = BLOCK_SIZE;
                integ.Hash = HexLower(sha.ComputeHash(data));
                if (data.Length == 0)
                {
                    integ.Blocks.Add(HexLower(sha.ComputeHash(new byte[0])));
                }
                else
                {
                    for (int off = 0; off < data.Length; off += BLOCK_SIZE)
                    {
                        int cnt = Math.Min(BLOCK_SIZE, data.Length - off);
                        integ.Blocks.Add(HexLower(sha.ComputeHash(data, off, cnt)));
                    }
                }
                return integ;
            }
        }

        private static byte[] ApplyOptionalXAppsBrandBadge(string asarEntryPath, byte[] content, bool enableBadge)
        {
            if (!enableBadge) return content;

            if (asarEntryPath == "dist/electron/locales/en_US/framework.json")
            {
                string txt = Encoding.UTF8.GetString(content);
                txt = txt.Replace("\"setDigRnewTitle1\": \"vivo Office Kit\"", "\"setDigRnewTitle1\": \"vivo Office Kit (English by X APPs)\"");
                txt = txt.Replace("\"setDigRnewMsg\": \"Already the latest version\"", "\"setDigRnewMsg\": \"Latest version • English Edition by X APPs\"");
                return Encoding.UTF8.GetBytes(txt);
            }
            if (asarEntryPath == "dist/electron/renderer.js" ||
                asarEntryPath == "dist/electron/child-window.js" ||
                asarEntryPath == "dist/electron/module-share-preview.js" ||
                asarEntryPath == "dist/electron/camera-preview~notice-prompt.js")
            {
                string txt = Encoding.UTF8.GetString(content);
                txt = txt.Replace("\\\"setDigRnewTitle1\\\":\\\"vivo Office Kit\\\"", "\\\"setDigRnewTitle1\\\":\\\"vivo Office Kit (English by X APPs)\\\"");
                txt = txt.Replace("\\\"setDigRnewMsg\\\":\\\"Already the latest version\\\"", "\\\"setDigRnewMsg\\\":\\\"Latest version • English Edition by X APPs\\\"");
                return Encoding.UTF8.GetBytes(txt);
            }
            return content;
        }

        public static void StopVivoProcesses(Action<string> log)
        {
            Process[] all = Process.GetProcesses();
            foreach (Process p in all)
            {
                try
                {
                    if (p.Id == Process.GetCurrentProcess().Id) continue;
                    string pn = p.ProcessName;
                    bool match = false;
                    for (int i = 0; i < VivoProcessNames.Length; i++)
                    {
                        if (string.Equals(pn, VivoProcessNames[i], StringComparison.OrdinalIgnoreCase))
                        {
                            match = true;
                            break;
                        }
                    }
                    if (!match && pn.IndexOf("vivo", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        pn.IndexOf("English-Setup", StringComparison.OrdinalIgnoreCase) < 0 &&
                        pn.IndexOf("XApps", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        match = true;
                    }
                    if (match)
                    {
                        log("  Stopping process: " + pn + " (PID " + p.Id + ")");
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                    }
                }
                catch { }
            }
            Thread.Sleep(1200);
        }

        private sealed class ChunkPlan
        {
            public bool IsMemory;
            public byte[] Data;
            public long SrcOffset;
            public long Size;
        }

        private static void PatchAsarArchive(
            string srcAsarPath,
            string dstAsarPath,
            List<PatchRecord> records,
            bool usesIntegrity,
            bool enableXAppsBadge,
            Action<string> log)
        {
            using (FileStream sf = new FileStream(srcAsarPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader br = new BinaryReader(sf))
            {
                uint p0 = br.ReadUInt32();
                uint hs = br.ReadUInt32();
                uint p2 = br.ReadUInt32();
                uint js = br.ReadUInt32();
                if (p0 != 4) throw new InvalidDataException("Invalid ASAR Pickle header.");

                byte[] jsonBytes = br.ReadBytes((int)js);
                string headerJson = Encoding.UTF8.GetString(jsonBytes);
                AsarNode root = AsarJson.Parse(headerJson);
                long srcBase = 8L + (long)hs;

                // Build index of existing packed entries
                Dictionary<string, AsarNode> existingNodes = new Dictionary<string, AsarNode>(StringComparer.Ordinal);
                CollectNodes(root, "", existingNodes);

                Dictionary<string, byte[]> replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                using (SHA256 sha = SHA256.Create())
                {
                    foreach (PatchRecord rec in records)
                    {
                        byte[] oldBytes;
                        AsarNode existNode;
                        if (existingNodes.TryGetValue(rec.Path, out existNode) && !existNode.Unpacked)
                        {
                            sf.Seek(srcBase + long.Parse(existNode.Offset), SeekOrigin.Begin);
                            oldBytes = br.ReadBytes((int)existNode.Size);
                        }
                        else
                        {
                            oldBytes = new byte[0];
                        }

                        byte[] newBytes;
                        if (oldBytes.Length > 0 && BytesEqual(sha.ComputeHash(oldBytes), rec.ExpectedSha256))
                        {
                            // Source is already patched!
                            newBytes = oldBytes;
                        }
                        else
                        {
                            newBytes = ApplyFastDelta(oldBytes, rec.Ops);
                            byte[] actualSha = sha.ComputeHash(newBytes);
                            if (!BytesEqual(actualSha, rec.ExpectedSha256))
                            {
                                throw new InvalidDataException("SHA-256 verification mismatch on " + rec.Path + ". Ensure vivo Office Kit v7.2.1 is installed.");
                            }
                        }

                        newBytes = ApplyOptionalXAppsBrandBadge(rec.Path, newBytes, enableXAppsBadge);

                        if (!existingNodes.ContainsKey(rec.Path))
                        {
                            InsertNewNode(root, rec.Path, newBytes, usesIntegrity);
                        }
                        replacements[rec.Path] = newBytes;
                    }
                }

                // Rewrite offsets & plan stream chunks
                List<ChunkPlan> chunks = new List<ChunkPlan>(existingNodes.Count + 8);
                long newOffset = 0;
                PlanAsarLayout(root, "", srcBase, replacements, usesIntegrity, chunks, ref newOffset);

                // Serialize new Chromium Pickle header
                byte[] outJsonBytes = Encoding.UTF8.GetBytes(AsarJson.Serialize(root));
                uint outJsLen = (uint)outJsonBytes.Length;
                uint padLen = (4U - (outJsLen % 4U)) % 4U;
                uint outP2 = 4U + outJsLen + padLen;
                uint outHs = 4U + outP2;

                string dstDir = Path.GetDirectoryName(dstAsarPath);
                if (!Directory.Exists(dstDir)) Directory.CreateDirectory(dstDir);
                string tmpPath = dstAsarPath + ".xapps_tmp";

                using (FileStream df = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 4 * 1024 * 1024))
                using (BinaryWriter bw = new BinaryWriter(df))
                {
                    bw.Write((uint)4);
                    bw.Write(outHs);
                    bw.Write(outP2);
                    bw.Write(outJsLen);
                    bw.Write(outJsonBytes);
                    for (uint p = 0; p < padLen; p++) bw.Write((byte)0);
                    bw.Flush();

                    byte[] copyBuf = new byte[4 * 1024 * 1024];
                    foreach (ChunkPlan cp in chunks)
                    {
                        if (cp.IsMemory)
                        {
                            df.Write(cp.Data, 0, cp.Data.Length);
                        }
                        else
                        {
                            sf.Seek(cp.SrcOffset, SeekOrigin.Begin);
                            long rem = cp.Size;
                            while (rem > 0)
                            {
                                int toRead = (int)Math.Min((long)copyBuf.Length, rem);
                                int got = sf.Read(copyBuf, 0, toRead);
                                if (got <= 0) throw new EndOfStreamException("Unexpected EOF reading ASAR payload.");
                                df.Write(copyBuf, 0, got);
                                rem -= got;
                            }
                        }
                    }
                }

                // Close source stream before atomic move if src == dst!
            }

            string finalTmp = dstAsarPath + ".xapps_tmp";
            if (File.Exists(dstAsarPath))
            {
                File.Copy(finalTmp, dstAsarPath, true);
                File.Delete(finalTmp);
            }
            else
            {
                File.Move(finalTmp, dstAsarPath);
            }
        }

        private static void CollectNodes(AsarNode n, string prefix, Dictionary<string, AsarNode> map)
        {
            if (n.Files != null)
            {
                foreach (KeyValuePair<string, AsarNode> kv in n.Files)
                {
                    string p = prefix.Length == 0 ? kv.Key : (prefix + "/" + kv.Key);
                    CollectNodes(kv.Value, p, map);
                }
            }
            else
            {
                map[prefix] = n;
            }
        }

        private static void InsertNewNode(AsarNode root, string path, byte[] data, bool usesIntegrity)
        {
            string[] parts = path.Split('/');
            AsarNode cur = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (cur.Files == null) cur.Files = new Dictionary<string, AsarNode>(StringComparer.Ordinal);
                AsarNode next;
                if (!cur.Files.TryGetValue(parts[i], out next))
                {
                    next = new AsarNode();
                    next.Files = new Dictionary<string, AsarNode>(StringComparer.Ordinal);
                    cur.Files[parts[i]] = next;
                }
                cur = next;
            }
            if (cur.Files == null) cur.Files = new Dictionary<string, AsarNode>(StringComparer.Ordinal);
            AsarNode leaf = new AsarNode();
            leaf.Size = data.Length;
            leaf.Offset = "0";
            leaf.IsNewAddition = true;
            if (usesIntegrity) leaf.Integrity = ComputeAsarIntegrity(data);
            cur.Files[parts[parts.Length - 1]] = leaf;
        }

        private static void PlanAsarLayout(
            AsarNode n,
            string prefix,
            long srcBase,
            Dictionary<string, byte[]> replacements,
            bool usesIntegrity,
            List<ChunkPlan> chunks,
            ref long newOffset)
        {
            if (n.Files != null)
            {
                foreach (KeyValuePair<string, AsarNode> kv in n.Files)
                {
                    string p = prefix.Length == 0 ? kv.Key : (prefix + "/" + kv.Key);
                    PlanAsarLayout(kv.Value, p, srcBase, replacements, usesIntegrity, chunks, ref newOffset);
                }
                return;
            }

            if (n.Unpacked) return;

            byte[] repData;
            if (n.IsNewAddition || replacements.TryGetValue(prefix, out repData))
            {
                byte[] d = replacements[prefix];
                n.IsNewAddition = false;
                n.Size = d.Length;
                n.Offset = newOffset.ToString();
                if (usesIntegrity || n.Integrity != null)
                    n.Integrity = ComputeAsarIntegrity(d);
                ChunkPlan cp = new ChunkPlan();
                cp.IsMemory = true;
                cp.Data = d;
                chunks.Add(cp);
                newOffset += d.Length;
            }
            else
            {
                long oldOff = long.Parse(n.Offset);
                long oldSz = n.Size;
                n.Offset = newOffset.ToString();
                ChunkPlan cp = new ChunkPlan();
                cp.IsMemory = false;
                cp.SrcOffset = srcBase + oldOff;
                cp.Size = oldSz;
                chunks.Add(cp);
                newOffset += oldSz;
            }
        }

        public static void RunInstall(
            string srcRoot,
            string dstRoot,
            bool createBackups,
            bool patchAppData,
            bool enableXAppsBadge,
            Action<int, string> progress)
        {
            bool isDryRun = !string.Equals(Path.GetFullPath(srcRoot).TrimEnd('\\'), Path.GetFullPath(dstRoot).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

            progress(5, "[1/6] Loading X APPs English localization pack...");
            List<PatchRecord> allRecords = LoadEmbeddedPatchPack();
            List<PatchRecord> mainRecs = new List<PatchRecord>();
            List<PatchRecord> vcRecs = new List<PatchRecord>();
            List<PatchRecord> fileRecs = new List<PatchRecord>();
            foreach (PatchRecord r in allRecords)
            {
                if (r.TargetType == 1) mainRecs.Add(r);
                else if (r.TargetType == 2) vcRecs.Add(r);
                else if (r.TargetType == 3) fileRecs.Add(r);
            }

            if (!isDryRun)
            {
                progress(12, "[2/6] Stopping background vivo Office Kit services...");
                StopVivoProcesses(delegate(string msg) { progress(14, msg); });
            }

            // Prepare backups if installing in-place
            string[] backupRelPaths = new string[]
            {
                @"resources\app.asar",
                @"vivoControl\resources\app.asar",
                @"pc_toast.exe",
                @"vivoScreen\vivoScreenUI.dll",
                @"vivoCamera\vivoScreen.rcc",
                @"phoneCall\languages\zh-CN.ini",
                @"skills\office-suite-notes\SKILL.md",
                @"vbs\JsonSafeTest.wsf"
            };

            if (!isDryRun && createBackups)
            {
                progress(20, "[3/6] Ensuring clean stock backups (.bak)...");
                foreach (string rel in backupRelPaths)
                {
                    string orig = Path.Combine(srcRoot, rel);
                    string bak = orig + ".bak";
                    if (File.Exists(orig) && !File.Exists(bak))
                    {
                        progress(22, "  Backing up " + rel + " -> .bak");
                        File.Copy(orig, bak, false);
                    }
                }
            }

            // 1. Patch MAIN resources\app.asar
            progress(30, "[4/6] Patching Main Electron Bundle (126 modules + SHA-256 integrity)...");
            string mainOrig = Path.Combine(srcRoot, @"resources\app.asar");
            string mainSrc = File.Exists(mainOrig + ".bak") ? (mainOrig + ".bak") : mainOrig;
            string mainDst = Path.Combine(dstRoot, @"resources\app.asar");
            PatchAsarArchive(mainSrc, mainDst, mainRecs, true, enableXAppsBadge, delegate(string m) { progress(50, m); });

            // 2. Patch vivoControl\resources\app.asar
            progress(72, "[5/6] Patching vivo Remote PC Bundle (29 modules)...");
            string vcOrig = Path.Combine(srcRoot, @"vivoControl\resources\app.asar");
            string vcSrc = File.Exists(vcOrig + ".bak") ? (vcOrig + ".bak") : vcOrig;
            string vcDst = Path.Combine(dstRoot, @"vivoControl\resources\app.asar");
            if (File.Exists(vcSrc))
            {
                PatchAsarArchive(vcSrc, vcDst, vcRecs, false, enableXAppsBadge, delegate(string m) { progress(78, m); });
            }

            // 3. Patch standalone binaries & resources
            progress(85, "[5/6] Patching native Toast, Virtual Camera, Screen UI & CLI modules...");
            using (SHA256 sha = SHA256.Create())
            {
                foreach (PatchRecord rec in fileRecs)
                {
                    string relWin = rec.Path.Replace('/', '\\');
                    string fOrig = Path.Combine(srcRoot, relWin);
                    string fSrc = File.Exists(fOrig + ".bak") ? (fOrig + ".bak") : fOrig;
                    byte[] oldB = (rec.Ops.Length > 0 && rec.Ops[0] == 1 && !File.Exists(fOrig + ".bak") && relWin.EndsWith("en-US.ini", StringComparison.OrdinalIgnoreCase))
                        ? new byte[0]
                        : (File.Exists(fSrc) ? File.ReadAllBytes(fSrc) : new byte[0]);

                    byte[] newB;
                    if (oldB.Length > 0 && BytesEqual(sha.ComputeHash(oldB), rec.ExpectedSha256))
                    {
                        newB = oldB;
                    }
                    else
                    {
                        newB = ApplyFastDelta(oldB, rec.Ops);
                        if (!BytesEqual(sha.ComputeHash(newB), rec.ExpectedSha256))
                            throw new InvalidDataException("SHA-256 mismatch on standalone file: " + relWin);
                    }

                    string fDst = Path.Combine(dstRoot, relWin);
                    string fDir = Path.GetDirectoryName(fDst);
                    if (!Directory.Exists(fDir)) Directory.CreateDirectory(fDir);
                    File.WriteAllBytes(fDst, newB);
                }
            }

            // 4. Localize %APPDATA%\pcsuite across user profiles
            if (!isDryRun && patchAppData)
            {
                progress(93, "[6/6] Updating Explorer context menu, Remote PC config & user databases...");
                PatchAllUserAppDataProfiles(delegate(string m) { progress(96, m); });
            }

            progress(100, "Complete! vivo Office Kit 100% English Edition by X APPs is ready.");
        }

        public static void RunRestoreOriginal(string installDir, Action<int, string> progress)
        {
            progress(10, "Stopping running vivo Office Kit services...");
            StopVivoProcesses(delegate(string m) { progress(15, m); });

            string[] backupRelPaths = new string[]
            {
                @"resources\app.asar",
                @"vivoControl\resources\app.asar",
                @"pc_toast.exe",
                @"vivoScreen\vivoScreenUI.dll",
                @"vivoCamera\vivoScreen.rcc",
                @"phoneCall\languages\zh-CN.ini",
                @"skills\office-suite-notes\SKILL.md",
                @"vbs\JsonSafeTest.wsf"
            };

            int restored = 0;
            for (int i = 0; i < backupRelPaths.Length; i++)
            {
                string rel = backupRelPaths[i];
                string dst = Path.Combine(installDir, rel);
                string bak = dst + ".bak";
                if (File.Exists(bak))
                {
                    progress(25 + (i * 8), "Restoring original " + rel + "...");
                    File.Copy(bak, dst, true);
                    restored++;
                }
            }

            string addedIni = Path.Combine(installDir, @"phoneCall\languages\en-US.ini");
            if (File.Exists(addedIni))
            {
                try { File.Delete(addedIni); } catch { }
            }

            if (restored == 0)
                throw new InvalidOperationException("No .bak backup files were found in " + installDir);

            progress(100, "Restored " + restored + " original stock files successfully.");
        }

        private static void PatchAllUserAppDataProfiles(Action<string> log)
        {
            List<string> appDataDirs = new List<string>();
            string currentAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "pcsuite");
            if (Directory.Exists(currentAppData)) appDataDirs.Add(currentAppData);

            try
            {
                string usersRoot = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                if (!string.IsNullOrEmpty(usersRoot) && Directory.Exists(usersRoot))
                {
                    foreach (string udir in Directory.GetDirectories(usersRoot))
                    {
                        string candidate = Path.Combine(udir, @"AppData\Roaming\pcsuite");
                        if (Directory.Exists(candidate) && !appDataDirs.Contains(candidate))
                            appDataDirs.Add(candidate);
                    }
                }
            }
            catch { }

            Dictionary<string, string> swMap = new Dictionary<string, string>
            {
                { "360壁纸", "360 Wallpaper" },
                { "小咪桌面", "Xiaomi Desktop" },
                { "飞火动态壁纸", "Feihuo Live Wallpaper" },
                { "雨季动态桌面", "Rainy Live Desktop" },
                { "璀璨星空动态桌面", "Starfield Live Desktop" },
                { "番茄动态壁纸", "Tomato Live Wallpaper" },
                { "火萤视频桌面", "Huoying Video Desktop" },
                { "小智桌面", "Xiaozhi Desktop" },
                { "小鸟壁纸", "Bird Wallpaper" },
                { "元气桌面", "Yuanqi Desktop" },
                { "芒果壁纸", "Mango Wallpaper" },
                { "UPUPOO动态壁纸", "UPUPOO Live Wallpaper" },
                { "小启壁纸", "Xiaoqi Wallpaper" },
                { "腾讯桌面整理", "Tencent Desktop Manager" },
                { "360桌面助手", "360 Desktop Assistant" },
                { "天翼云电脑", "eCloud PC" },
                { "达龙云电脑", "Dalong Cloud PC" },
                { "极云普惠云电脑", "Jiyun Cloud PC" },
                { "顺网云电脑", "Shunwang Cloud PC" },
                { "阿里-无影云电脑", "Alibaba Wuying Cloud PC" }
            };

            foreach (string ad in appDataDirs)
            {
                // 1. vivocontrol\config.json
                string vcCfg = Path.Combine(ad, @"vivocontrol\config.json");
                if (File.Exists(vcCfg))
                {
                    try
                    {
                        string txt = File.ReadAllText(vcCfg, Encoding.UTF8);
                        txt = Regex.Replace(txt, "\"lang\"\\s*:\\s*\"[^\"]+\"", "\"lang\": \"vus\"");
                        txt = Regex.Replace(txt, "\"language\"\\s*:\\s*\"[^\"]+\"", "\"language\": \"en_US\"");
                        txt = Regex.Replace(txt, "\"LanguageTag\"\\s*:\\s*\"[^\"]+\"", "\"LanguageTag\": \"en_US\"");
                        foreach (KeyValuePair<string, string> kv in swMap)
                        {
                            txt = txt.Replace("\"name\": \"" + kv.Key + "\"", "\"name\": \"" + kv.Value + "\"");
                        }
                        File.WriteAllText(vcCfg, txt, new UTF8Encoding(false));
                        log("  Updated vivocontrol\\config.json -> English (vus / en_US)");
                    }
                    catch { }
                }

                // 2. RightClickMenu\config.xml
                string rcXml = Path.Combine(ad, @"RightClickMenu\config.xml");
                if (File.Exists(rcXml))
                {
                    try
                    {
                        string xml = File.ReadAllText(rcXml, Encoding.UTF8);
                        xml = xml.Replace("text=\"使用vivo办公套件发送到vivo设备\"", "text=\"Send to vivo device with vivo Office Kit\"");
                        xml = xml.Replace("text=\"连接其他vivo设备\"", "text=\"Connect to other vivo devices\"");
                        File.WriteAllText(rcXml, xml, new UTF8Encoding(false));
                        log("  Updated Windows Explorer Right-Click Menu -> English");
                    }
                    catch { }
                }

                // 3. log\framework_log\log\config.ini
                string fwIni = Path.Combine(ad, @"log\framework_log\log\config.ini");
                if (File.Exists(fwIni))
                {
                    try
                    {
                        string ini = File.ReadAllText(fwIni, Encoding.UTF8);
                        ini = Regex.Replace(ini, "(?m)^LanguageID=.*$", "LanguageID=1033");
                        ini = Regex.Replace(ini, "(?m)^LanguageTag=.*$", "LanguageTag=en_US");
                        File.WriteAllText(fwIni, ini, new UTF8Encoding(false));
                    }
                    catch { }
                }

                // 4. SQLite DB updates via built-in Windows 10/11 winsqlite3.dll
                string noteDb = Path.Combine(ad, @"database\NoteSync.db");
                if (File.Exists(noteDb))
                {
                    string sql =
                        "UPDATE ToDoCategory SET name='Yellow' WHERE name='黄色';" +
                        "UPDATE ToDoCategory SET name='Green' WHERE name='绿色';" +
                        "UPDATE ToDoCategory SET name='Blue' WHERE name='蓝色';" +
                        "UPDATE ToDoCategory SET name='Orange' WHERE name='橙色';" +
                        "UPDATE ToDoCategory SET name='Red' WHERE name='红色';" +
                        "UPDATE ToDoCategory SET name='To-dos' WHERE name='待办列表';";
                    if (WinSqlite3.ExecuteSql(noteDb, sql))
                        log("  Updated NoteSync.db default To-do categories -> English");
                }

                string cfgDb = Path.Combine(ad, @"database\Config.db");
                if (File.Exists(cfgDb))
                {
                    string sql =
                        "UPDATE SoftwareSet SET otherCalendar=0 WHERE otherCalendar!=0;" +
                        "UPDATE User SET regionName='China' WHERE regionName='中国';";
                    if (WinSqlite3.ExecuteSql(cfgDb, sql))
                        log("  Updated Config.db calendar & region labels -> English");
                }
            }
        }
    }

    // =========================================================================
    // 4. Custom Sleek Dark-Mode X APPs Windows GUI Controls & Main Setup Form
    // =========================================================================
    internal sealed class XProgressBar : Control
    {
        private int _value;
        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(0, Math.Min(100, value));
                if (_value != v) { _value = v; Invalidate(); }
            }
        }

        public XProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Height = 10;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(26, 28, 38)))
            using (Pen borderPen = new Pen(Color.FromArgb(46, 49, 64)))
            {
                g.FillRectangle(trackBrush, 0, 0, Width, Height);
                g.DrawRectangle(borderPen, rect);
            }
            if (_value > 0)
            {
                int fillW = Math.Max(4, (int)Math.Round((Width - 2) * (_value / 100.0)));
                Rectangle fillRect = new Rectangle(1, 1, fillW, Height - 2);
                using (LinearGradientBrush grad = new LinearGradientBrush(
                    fillRect,
                    Color.FromArgb(215, 22, 36),
                    Color.FromArgb(255, 62, 74),
                    LinearGradientMode.Horizontal))
                {
                    g.FillRectangle(grad, fillRect);
                }
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        public const string GithubRepoUrl = "https://github.com/xApps-lk/vivo-office-kit-english";
        public const string GithubProfileUrl = "https://github.com/xApps-lk";
        public const string OfficialVivoDownloadUrl = "https://pcsuite.vivo.com.cn/";

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        private readonly Color BgObsidian = Color.FromArgb(10, 10, 14);
        private readonly Color BgCard = Color.FromArgb(18, 19, 27);
        private readonly Color BorderSubtle = Color.FromArgb(44, 47, 62);
        private readonly Color AccentCrimson = Color.FromArgb(228, 30, 44);
        private readonly Color AccentCrimsonHover = Color.FromArgb(248, 48, 62);
        private readonly Color TextPrimary = Color.FromArgb(245, 246, 250);
        private readonly Color TextMuted = Color.FromArgb(154, 160, 178);

        private TextBox _txtPath;
        private Label _lblStatusBadge;
        private Button _btnBrowse;
        private Button _btnGetOfficial;
        private CheckBox _chkBackup;
        private CheckBox _chkAppData;
        private CheckBox _chkXAppsBadge;
        private CheckBox _chkLaunchAfter;
        private XProgressBar _progress;
        private Label _lblProgressPct;
        private TextBox _txtLog;
        private Button _btnInstall;
        private Button _btnRestore;
        private bool _isBusy;
        private float _dpiScale = 1.0f;

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        public SetupForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            using (Graphics g = CreateGraphics())
            {
                _dpiScale = g.DpiX / 96.0f;
                if (_dpiScale < 1.0f) _dpiScale = 1.0f;
            }

            Text = "vivo Office Kit — English Edition Setup by X APPs";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(760), S(624));
            BackColor = BgObsidian;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            DoubleBuffered = true;

            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null) Icon = exeIcon;
            }
            catch { }

            BuildUi();
            _txtPath.Text = PatchEngine.AutoDetectInstallDir();
            RefreshDetectionState();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            // Top crimson brand bar + 1px outer window frame
            using (LinearGradientBrush topGrad = new LinearGradientBrush(
                new Rectangle(0, 0, Width, S(3)),
                Color.FromArgb(255, 255, 255),
                AccentCrimson,
                LinearGradientMode.Horizontal))
            {
                g.FillRectangle(topGrad, 0, 0, Width, S(3));
            }
            using (Pen borderPen = new Pen(Color.FromArgb(52, 54, 70), 1))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        }

        private void EnableDrag(Control ctrl)
        {
            ctrl.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, 0x2, 0);
                }
            };
        }

        private Panel CreateCard(int x, int y, int w, int h)
        {
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(w, h);
            p.BackColor = BgCard;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(BorderSubtle))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }

        private Button CreateStyledButton(string text, int x, int y, int w, int h, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.UseMnemonic = false;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Font = new Font("Segoe UI", primary ? 9.75f : 9f, primary ? FontStyle.Bold : FontStyle.Regular);
            if (primary)
            {
                b.BackColor = AccentCrimson;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = AccentCrimsonHover;
            }
            else
            {
                b.BackColor = Color.FromArgb(26, 28, 38);
                b.ForeColor = Color.FromArgb(220, 224, 235);
                b.FlatAppearance.BorderColor = Color.FromArgb(60, 64, 82);
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(38, 41, 56);
            }
            return b;
        }

        private void BuildUi()
        {
            // 1. Custom Title Bar
            Panel titleBar = new Panel();
            titleBar.Location = new Point(1, S(3));
            titleBar.Size = new Size(Width - 2, S(38));
            titleBar.BackColor = Color.FromArgb(13, 14, 20);
            EnableDrag(titleBar);

            Label lblWinTitle = new Label();
            lblWinTitle.Text = "X APPs  •  vivo Office Kit English Setup v1.0.0";
            lblWinTitle.UseMnemonic = false;
            lblWinTitle.Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
            lblWinTitle.ForeColor = Color.FromArgb(190, 195, 210);
            lblWinTitle.Location = new Point(S(16), S(10));
            lblWinTitle.AutoSize = true;
            EnableDrag(lblWinTitle);
            titleBar.Controls.Add(lblWinTitle);

            Button btnMin = CreateTitleBtn("—", Width - S(82));
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            Button btnClose = CreateTitleBtn("✕", Width - S(42));
            btnClose.FlatAppearance.MouseOverBackColor = AccentCrimson;
            btnClose.Click += delegate { if (!_isBusy) Close(); };
            titleBar.Controls.Add(btnMin);
            titleBar.Controls.Add(btnClose);
            Controls.Add(titleBar);

            // 2. Hero Brand Section
            PictureBox picLogo = new PictureBox();
            picLogo.Location = new Point(S(26), S(56));
            picLogo.Size = new Size(S(76), S(76));
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            try
            {
                Stream logoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("xapps-logo.png");
                if (logoStream != null) picLogo.Image = Image.FromStream(logoStream);
            }
            catch { }
            EnableDrag(picLogo);
            Controls.Add(picLogo);

            Label lblBrandPill = new Label();
            lblBrandPill.Text = "  X APPs OFFICIAL RELEASE  ";
            lblBrandPill.UseMnemonic = false;
            lblBrandPill.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblBrandPill.BackColor = Color.FromArgb(44, 12, 18);
            lblBrandPill.ForeColor = Color.FromArgb(255, 110, 120);
            lblBrandPill.Location = new Point(S(118), S(54));
            lblBrandPill.AutoSize = true;
            lblBrandPill.Padding = new Padding(S(4), S(2), S(4), S(2));
            Controls.Add(lblBrandPill);

            Label lblHeroTitle = new Label();
            lblHeroTitle.Text = "vivo Office Kit — 100% English Edition";
            lblHeroTitle.UseMnemonic = false;
            lblHeroTitle.Font = new Font("Segoe UI", 16.5f, FontStyle.Bold);
            lblHeroTitle.ForeColor = Color.White;
            lblHeroTitle.Location = new Point(S(114), S(77));
            lblHeroTitle.AutoSize = true;
            EnableDrag(lblHeroTitle);
            Controls.Add(lblHeroTitle);

            Label lblHeroSub = new Label();
            lblHeroSub.Text = "Translates all UI, Origin Notes AI, Remote PC, Timezones & Error Messages (OriginOS Sync intact).";
            lblHeroSub.UseMnemonic = false;
            lblHeroSub.Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            lblHeroSub.ForeColor = TextMuted;
            lblHeroSub.Location = new Point(S(117), S(112));
            lblHeroSub.AutoSize = true;
            Controls.Add(lblHeroSub);

            // 3. Target Directory Card
            Panel cardTarget = CreateCard(S(26), S(148), S(708), S(96));
            Label lblDirHeader = new Label();
            lblDirHeader.Text = "VIVO OFFICE KIT INSTALLATION DIRECTORY";
            lblDirHeader.UseMnemonic = false;
            lblDirHeader.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblDirHeader.ForeColor = TextMuted;
            lblDirHeader.Location = new Point(S(16), S(12));
            lblDirHeader.AutoSize = true;
            cardTarget.Controls.Add(lblDirHeader);

            _lblStatusBadge = new Label();
            _lblStatusBadge.UseMnemonic = false;
            _lblStatusBadge.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            _lblStatusBadge.Location = new Point(S(290), S(11));
            _lblStatusBadge.Size = new Size(S(402), S(20));
            _lblStatusBadge.TextAlign = ContentAlignment.MiddleRight;
            cardTarget.Controls.Add(_lblStatusBadge);

            _txtPath = new TextBox();
            _txtPath.Location = new Point(S(16), S(37));
            _txtPath.Size = new Size(S(436), S(28));
            _txtPath.BackColor = Color.FromArgb(11, 12, 17);
            _txtPath.ForeColor = Color.White;
            _txtPath.BorderStyle = BorderStyle.FixedSingle;
            _txtPath.Font = new Font("Consolas", 9.5f);
            _txtPath.TextChanged += delegate { RefreshDetectionState(); };
            cardTarget.Controls.Add(_txtPath);

            _btnBrowse = CreateStyledButton("Browse...", S(462), S(35), S(104), S(30), false);
            _btnBrowse.Click += OnBrowseClick;
            cardTarget.Controls.Add(_btnBrowse);

            _btnGetOfficial = CreateStyledButton("Get vivo App ↗", S(574), S(35), S(118), S(30), false);
            _btnGetOfficial.Click += delegate { OpenUrl(OfficialVivoDownloadUrl); };
            cardTarget.Controls.Add(_btnGetOfficial);

            Label lblTargetHint = new Label();
            lblTargetHint.Text = "Supports official Chinese vivo Office Kit (pcsuite v7.2.x + vivo Remote PC v3.0.x). Install official app first if missing.";
            lblTargetHint.UseMnemonic = false;
            lblTargetHint.Font = new Font("Segoe UI", 8f);
            lblTargetHint.ForeColor = Color.FromArgb(120, 126, 144);
            lblTargetHint.Location = new Point(S(16), S(70));
            lblTargetHint.AutoSize = true;
            cardTarget.Controls.Add(lblTargetHint);
            Controls.Add(cardTarget);

            // 4. Configuration Options Card
            Panel cardOpts = CreateCard(S(26), S(256), S(708), S(130));
            Label lblOptHeader = new Label();
            lblOptHeader.Text = "INSTALLATION OPTIONS";
            lblOptHeader.UseMnemonic = false;
            lblOptHeader.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblOptHeader.ForeColor = TextMuted;
            lblOptHeader.Location = new Point(S(16), S(11));
            lblOptHeader.AutoSize = true;
            cardOpts.Controls.Add(lblOptHeader);

            _chkBackup = CreateCheck("Create automatic stock backups (.bak) for 1-click original Chinese restore", S(18), S(34), true);
            _chkAppData = CreateCheck("Localize Windows Explorer right-click menu, Remote PC config & user databases", S(18), S(57), true);
            _chkXAppsBadge = CreateCheck("Include subtle \"English Edition by X APPs\" credit in Settings > Version Info", S(18), S(80), true);
            _chkLaunchAfter = CreateCheck("Launch vivo Office Kit automatically after installation completes", S(18), S(103), true);

            cardOpts.Controls.Add(_chkBackup);
            cardOpts.Controls.Add(_chkAppData);
            cardOpts.Controls.Add(_chkXAppsBadge);
            cardOpts.Controls.Add(_chkLaunchAfter);
            Controls.Add(cardOpts);

            // 5. Progress & Live Log Console Card
            Panel cardLog = CreateCard(S(26), S(398), S(708), S(156));
            Label lblProgTitle = new Label();
            lblProgTitle.Text = "LIVE PATCHER CONSOLE";
            lblProgTitle.UseMnemonic = false;
            lblProgTitle.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblProgTitle.ForeColor = TextMuted;
            lblProgTitle.Location = new Point(S(16), S(11));
            lblProgTitle.AutoSize = true;
            cardLog.Controls.Add(lblProgTitle);

            _lblProgressPct = new Label();
            _lblProgressPct.Text = "Ready";
            _lblProgressPct.UseMnemonic = false;
            _lblProgressPct.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            _lblProgressPct.ForeColor = Color.FromArgb(220, 224, 235);
            _lblProgressPct.Location = new Point(S(560), S(10));
            _lblProgressPct.Size = new Size(S(132), S(18));
            _lblProgressPct.TextAlign = ContentAlignment.MiddleRight;
            cardLog.Controls.Add(_lblProgressPct);

            _progress = new XProgressBar();
            _progress.Location = new Point(S(16), S(33));
            _progress.Size = new Size(S(676), S(10));
            cardLog.Controls.Add(_progress);

            _txtLog = new TextBox();
            _txtLog.Location = new Point(S(16), S(52));
            _txtLog.Size = new Size(S(676), S(90));
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BackColor = Color.FromArgb(10, 11, 15);
            _txtLog.ForeColor = Color.FromArgb(186, 194, 212);
            _txtLog.BorderStyle = BorderStyle.FixedSingle;
            _txtLog.Font = new Font("Consolas", 8.5f);
            _txtLog.Text = "[X APPs] Ready to install 100% English localization (2,712 UI & error strings, 350 timezones, TinyMCE & Remote PC).\r\n";
            cardLog.Controls.Add(_txtLog);
            Controls.Add(cardLog);

            // 6. Footer Brand Links & CTA Buttons
            Button btnGithub = CreateStyledButton("GitHub @xApps-lk ↗", S(26), S(568), S(166), S(40), false);
            btnGithub.Click += delegate { OpenUrl(GithubProfileUrl); };
            Controls.Add(btnGithub);

            Button btnStar = CreateStyledButton("★ Star Project", S(200), S(568), S(132), S(40), false);
            btnStar.Click += delegate { OpenUrl(GithubRepoUrl); };
            Controls.Add(btnStar);

            _btnRestore = CreateStyledButton("Restore Original", S(392), S(568), S(142), S(40), false);
            _btnRestore.Click += OnRestoreClick;
            Controls.Add(_btnRestore);

            _btnInstall = CreateStyledButton("Install English Edition", S(542), S(568), S(192), S(40), true);
            _btnInstall.Click += OnInstallClick;
            Controls.Add(_btnInstall);
        }

        private Button CreateTitleBtn(string txt, int x)
        {
            Button b = new Button();
            b.Text = txt;
            b.UseMnemonic = false;
            b.Location = new Point(x, 0);
            b.Size = new Size(S(40), S(38));
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, 34, 46);
            b.ForeColor = Color.FromArgb(200, 205, 220);
            b.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private CheckBox CreateCheck(string text, int x, int y, bool isChecked)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.UseMnemonic = false;
            c.Location = new Point(x, y);
            c.AutoSize = true;
            c.Checked = isChecked;
            c.ForeColor = Color.FromArgb(224, 228, 238);
            c.Font = new Font("Segoe UI", 8.75f);
            c.Cursor = Cursors.Hand;
            return c;
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private void RefreshDetectionState()
        {
            string dir = (_txtPath.Text ?? "").Trim();
            bool valid = PatchEngine.IsValidPcsuiteDir(dir);
            bool hasBak = PatchEngine.HasBackups(dir);

            if (valid)
            {
                _lblStatusBadge.Text = hasBak
                    ? "● Detected (Backup Ready — Re-install / Restore)"
                    : "● vivo Office Kit Detected — Ready to Patch";
                _lblStatusBadge.ForeColor = Color.FromArgb(68, 218, 132);
                _btnInstall.Enabled = !_isBusy;
                _btnRestore.Enabled = !_isBusy && hasBak;
            }
            else
            {
                _lblStatusBadge.Text = "▲ pcsuite.exe not found at this path";
                _lblStatusBadge.ForeColor = Color.FromArgb(255, 180, 70);
                _btnInstall.Enabled = false;
                _btnRestore.Enabled = false;
            }
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "Select your vivo Office Kit (pcsuite) installation folder:";
                fbd.SelectedPath = _txtPath.Text;
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    _txtPath.Text = fbd.SelectedPath;
                }
            }
        }

        private void AppendLog(string msg)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), msg);
                return;
            }
            _txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + "\r\n");
        }

        private void UpdateProgress(int pct, string msg)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<int, string>(UpdateProgress), pct, msg);
                return;
            }
            _progress.Value = pct;
            _lblProgressPct.Text = pct + "%";
            AppendLog(msg);
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            _txtPath.Enabled = !busy;
            _btnBrowse.Enabled = !busy;
            _chkBackup.Enabled = !busy;
            _chkAppData.Enabled = !busy;
            _chkXAppsBadge.Enabled = !busy;
            _chkLaunchAfter.Enabled = !busy;
            RefreshDetectionState();
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            string dir = _txtPath.Text.Trim();
            if (!PatchEngine.IsValidPcsuiteDir(dir)) return;

            bool doBackup = _chkBackup.Checked;
            bool doAppData = _chkAppData.Checked;
            bool doBadge = _chkXAppsBadge.Checked;
            bool doLaunch = _chkLaunchAfter.Checked;

            SetBusy(true);
            _txtLog.Clear();
            AppendLog("Starting X APPs English Edition installation into: " + dir);

            Thread worker = new Thread(delegate()
            {
                try
                {
                    PatchEngine.RunInstall(dir, dir, doBackup, doAppData, doBadge, UpdateProgress);
                    Invoke(new Action(delegate()
                    {
                        SetBusy(false);
                        _lblProgressPct.Text = "100% • Done";
                        if (doLaunch)
                        {
                            string exe = Path.Combine(dir, "pcsuite.exe");
                            if (File.Exists(exe))
                            {
                                AppendLog("Launching vivo Office Kit...");
                                try { Process.Start(exe, "--target=/home"); } catch { }
                            }
                        }
                        MessageBox.Show(
                            this,
                            "vivo Office Kit — 100% English Edition by X APPs has been installed successfully!\n\n" +
                            "Enjoy full English UI & error messages with full OriginOS Cloud connectivity.\n" +
                            "Follow more releases by X APPs at github.com/xApps-lk",
                            "X APPs — Installation Complete",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Invoke(new Action(delegate()
                    {
                        SetBusy(false);
                        _lblProgressPct.Text = "Error";
                        AppendLog("ERROR: " + ex.Message);
                        MessageBox.Show(
                            this,
                            "Installation encountered an error:\n\n" + ex.Message,
                            "X APPs Setup Error",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void OnRestoreClick(object sender, EventArgs e)
        {
            string dir = _txtPath.Text.Trim();
            if (!PatchEngine.HasBackups(dir)) return;

            DialogResult dr = MessageBox.Show(
                this,
                "Restore original stock Chinese vivo Office Kit files from .bak backups?",
                "X APPs — Confirm Restore",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (dr != DialogResult.Yes) return;

            SetBusy(true);
            _txtLog.Clear();
            Thread worker = new Thread(delegate()
            {
                try
                {
                    PatchEngine.RunRestoreOriginal(dir, UpdateProgress);
                    Invoke(new Action(delegate()
                    {
                        SetBusy(false);
                        _lblProgressPct.Text = "Restored";
                        MessageBox.Show(
                            this,
                            "Original stock files have been restored successfully.",
                            "X APPs — Restore Complete",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }));
                }
                catch (Exception ex)
                {
                    Invoke(new Action(delegate()
                    {
                        SetBusy(false);
                        AppendLog("RESTORE ERROR: " + ex.Message);
                        MessageBox.Show(this, ex.Message, "Restore Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }
    }

    // =========================================================================
    // 5. Entry Point (Supports Auto-UAC Self-Elevation + CLI --dry-run & --silent)
    // =========================================================================
    internal static class Program
    {
        private static bool IsAdministrator()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            // CLI screenshot preview generator for README & UI verification: --screenshot <pngPath>
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--screenshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string pngOut = args[i + 1];
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (SetupForm f = new SetupForm())
                    {
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(120, 120);
                        f.Show();
                        f.Refresh();
                        Application.DoEvents();
                        Thread.Sleep(120);
                        Application.DoEvents();
                        using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                            string dir = Path.GetDirectoryName(pngOut);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            bmp.Save(pngOut, System.Drawing.Imaging.ImageFormat.Png);
                        }
                        f.Close();
                    }
                    return 0;
                }
            }

            // CLI test/automation mode: --dry-run <outDir> [--source <pcsuiteDir>] [--no-badge]
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--dry-run", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string outDir = args[i + 1];
                    string srcDir = PatchEngine.AutoDetectInstallDir();
                    bool badge = true;
                    for (int j = 0; j < args.Length; j++)
                    {
                        if (string.Equals(args[j], "--source", StringComparison.OrdinalIgnoreCase) && j + 1 < args.Length)
                            srcDir = args[j + 1];
                        if (string.Equals(args[j], "--no-badge", StringComparison.OrdinalIgnoreCase))
                            badge = false;
                    }
                    try
                    {
                        PatchEngine.RunInstall(srcDir, outDir, false, false, badge, delegate(int pct, string msg)
                        {
                            Console.WriteLine(string.Format("[{0,3}%] {1}", pct, msg));
                        });
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("DRY_RUN_FAILED: " + ex);
                        return 1;
                    }
                }
            }

            // Interactive GUI mode: automatically request Windows UAC Administrator privileges if not elevated
            if (!IsAdministrator())
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Application.ExecutablePath;
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    if (args.Length > 0)
                        psi.Arguments = string.Join(" ", args);
                    Process.Start(psi);
                    return 0;
                }
                catch
                {
                    MessageBox.Show(
                        "Administrator privileges are required to patch vivo Office Kit inside Program Files.\nPlease click 'Yes' on the Windows UAC prompt.",
                        "X APPs — Administrator Required",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
