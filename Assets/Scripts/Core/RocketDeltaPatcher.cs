using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TikTokBattleChaos.Core
{
    /// <summary>
    /// Pure managed C# byte-exact Binary Delta Patcher (RPATCH01) for BOTH Android APK and Windows files.
    /// - Uses O(1) Adler-32 rolling hash block matching + greedy forward match extension so unchanged
    ///   assets/libraries inside an APK (40+ MB) are copied directly from the installed base APK even
    ///   when shifted by arbitrary byte offsets!
    /// - Reconstructs a 100% BIT-FOR-BIT IDENTICAL signed APK (preserving APK Signature Scheme v2/v3!)
    ///   and verifies BOTH base SHA-256 and final reconstructed SHA-256.
    /// - Zero native plugins, low RAM streaming (~1 MB on Android), safe automatic fallback on mismatch.
    /// </summary>
    public static class RocketDeltaPatcher
    {
        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("RPATCH01");
        public const int DefaultBlockSize = 4096;
        private const byte OpEnd = 0x00;
        private const byte OpCopy = 0x01;
        private const byte OpInsert = 0x02;
        private const uint ModAdler = 65521u;

        public sealed class PatchHeader
        {
            public long BaseLength;
            public long TargetLength;
            public byte[] BaseSha256;
            public byte[] TargetSha256;
        }

        public static byte[] ComputeFileSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            {
                return sha.ComputeHash(fs);
            }
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            byte[] hash = ComputeFileSha256(filePath);
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        public static bool IsValidPatchHeader(string patchFilePath)
        {
            try
            {
                if (!File.Exists(patchFilePath)) return false;
                using (var fs = new FileStream(patchFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length < 88) return false;
                    byte[] m = new byte[8];
                    if (fs.Read(m, 0, 8) != 8) return false;
                    return BytesEqual(m, Magic);
                }
            }
            catch
            {
                return false;
            }
        }

        public static PatchHeader ReadHeader(string patchFilePath)
        {
            using (var fs = new FileStream(patchFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false))
            {
                return ReadHeaderFromReader(br);
            }
        }

        /// <summary>
        /// Generates a compact GZip-compressed RPATCH01 delta from oldFilePath -> newFilePath.
        /// Runs on the developer's build PC during release packaging.
        /// </summary>
        public static long CreatePatch(string oldFilePath, string newFilePath, string patchOutputPath, int blockSize = DefaultBlockSize)
        {
            if (string.IsNullOrEmpty(oldFilePath) || !File.Exists(oldFilePath))
                throw new FileNotFoundException("Base file not found", oldFilePath);
            if (string.IsNullOrEmpty(newFilePath) || !File.Exists(newFilePath))
                throw new FileNotFoundException("Target file not found", newFilePath);
            blockSize = Math.Max(256, blockSize);

            byte[] oldBytes = File.ReadAllBytes(oldFilePath);
            byte[] newBytes = File.ReadAllBytes(newFilePath);
            byte[] oldSha = ComputeSha256(oldBytes);
            byte[] newSha = ComputeSha256(newBytes);

            // Index every aligned blockSize chunk in oldBytes by its rolling Adler-32 checksum!
            var index = new Dictionary<uint, List<int>>(Math.Max(64, oldBytes.Length / blockSize));
            for (int pos = 0; pos + blockSize <= oldBytes.Length; pos += blockSize)
            {
                uint h = ComputeAdler32(oldBytes, pos, blockSize, out _, out _);
                if (!index.TryGetValue(h, out List<int> list))
                {
                    list = new List<int>(2);
                    index[h] = list;
                }
                if (list.Count < 8) list.Add(pos); // cap bucket depth for guaranteed O(N) runtime on repetitive files
            }

            string dir = Path.GetDirectoryName(patchOutputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var outFs = new FileStream(patchOutputPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            using (var hdrWriter = new BinaryWriter(outFs, Encoding.UTF8, leaveOpen: true))
            {
                // Uncompressed 88-byte header (fast pre-flight verification without decompressing!)
                hdrWriter.Write(Magic);
                hdrWriter.Write((long)oldBytes.Length);
                hdrWriter.Write((long)newBytes.Length);
                hdrWriter.Write(oldSha);
                hdrWriter.Write(newSha);
                hdrWriter.Flush();

                using (var gz = new GZipStream(outFs, CompressionLevel.Optimal, leaveOpen: true))
                using (var bw = new BinaryWriter(gz, Encoding.UTF8, leaveOpen: true))
                {
                    int newLen = newBytes.Length;
                    int oldLen = oldBytes.Length;
                    int pos = 0;
                    int literalStart = 0;

                    bool hasRoll = false;
                    uint rollA = 1, rollB = 0;
                    uint rollModBlock = (uint)(blockSize % (int)ModAdler);

                    void FlushLiterals(int upTo)
                    {
                        int litLen = upTo - literalStart;
                        if (litLen <= 0) return;
                        bw.Write(OpInsert);
                        bw.Write(litLen);
                        bw.Write(newBytes, literalStart, litLen);
                        literalStart = upTo;
                    }

                    while (pos + blockSize <= newLen)
                    {
                        uint h;
                        if (!hasRoll)
                        {
                            h = ComputeAdler32(newBytes, pos, blockSize, out rollA, out rollB);
                            hasRoll = true;
                        }
                        else
                        {
                            // O(1) Adler-32 rolling step: remove byte[pos-1], add byte[pos+blockSize-1]
                            byte outB = newBytes[pos - 1];
                            byte inB = newBytes[pos + blockSize - 1];
                            rollA = (rollA + ModAdler - outB + inB) % ModAdler;
                            uint sub = (rollModBlock * outB) % ModAdler;
                            rollB = (rollB + ModAdler - sub + rollA + ModAdler - 1u) % ModAdler;
                            h = (rollB << 16) | rollA;
                        }

                        int matchedOldPos = -1;
                        if (index.TryGetValue(h, out List<int> candidates))
                        {
                            for (int ci = 0; ci < candidates.Count; ci++)
                            {
                                int cand = candidates[ci];
                                if (RegionEquals(oldBytes, cand, newBytes, pos, blockSize))
                                {
                                    matchedOldPos = cand;
                                    break;
                                }
                            }
                        }

                        if (matchedOldPos >= 0)
                        {
                            // Extend match backward into pending literals if possible, and greedily forward!
                            int back = 0;
                            int maxBack = Math.Min(pos - literalStart, matchedOldPos);
                            while (back < maxBack && oldBytes[matchedOldPos - 1 - back] == newBytes[pos - 1 - back])
                                back++;
                            matchedOldPos -= back;
                            pos -= back;

                            int matchLen = blockSize + back;
                            int maxFwd = Math.Min(oldLen - matchedOldPos, newLen - pos);
                            while (matchLen < maxFwd && oldBytes[matchedOldPos + matchLen] == newBytes[pos + matchLen])
                                matchLen++;

                            FlushLiterals(pos);
                            bw.Write(OpCopy);
                            bw.Write((long)matchedOldPos);
                            bw.Write(matchLen);

                            pos += matchLen;
                            literalStart = pos;
                            hasRoll = false;
                        }
                        else
                        {
                            pos++;
                        }
                    }

                    FlushLiterals(newLen);
                    bw.Write(OpEnd);
                    bw.Flush();
                }
            }

            return new FileInfo(patchOutputPath).Length;
        }

        /// <summary>
        /// Streaming low-RAM patch application: reconstructs targetOutputPath bit-for-bit from
        /// baseFilePath + patchFilePath, verifying BOTH base SHA-256 and final target SHA-256.
        /// Safe to run on a background thread on Android & Windows!
        /// </summary>
        public static bool ApplyPatch(
            string baseFilePath,
            string patchFilePath,
            string targetOutputPath,
            out string error,
            Action<float> progressCallback = null)
        {
            error = string.Empty;
            try
            {
                if (string.IsNullOrEmpty(baseFilePath) || !File.Exists(baseFilePath))
                {
                    error = "Không tìm thấy gói cài đặt gốc trên thiết bị.";
                    return false;
                }
                if (string.IsNullOrEmpty(patchFilePath) || !File.Exists(patchFilePath))
                {
                    error = "Không tìm thấy file bản vá.";
                    return false;
                }

                using (var patchFs = new FileStream(patchFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                using (var hdrReader = new BinaryReader(patchFs, Encoding.UTF8, leaveOpen: true))
                {
                    PatchHeader hdr = ReadHeaderFromReader(hdrReader);
                    if (hdr == null)
                    {
                        error = "File bản vá không đúng định dạng RPATCH01.";
                        return false;
                    }

                    long actualBaseLen = new FileInfo(baseFilePath).Length;
                    if (actualBaseLen != hdr.BaseLength)
                    {
                        error = "Phiên bản hiện tại khác bản gốc của gói vá (chuyển sang tải bản đầy đủ).";
                        return false;
                    }

                    byte[] actualBaseSha = ComputeFileSha256(baseFilePath);
                    if (!BytesEqual(actualBaseSha, hdr.BaseSha256))
                    {
                        error = "Mã kiểm tra bản gốc không khớp (chuyển sang tải bản đầy đủ).";
                        return false;
                    }

                    string outDir = Path.GetDirectoryName(targetOutputPath);
                    if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
                    if (File.Exists(targetOutputPath)) File.Delete(targetOutputPath);

                    byte[] copyBuf = new byte[65536];
                    long writtenTotal = 0;

                    using (var baseFs = new FileStream(baseFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
                    using (var outFs = new FileStream(targetOutputPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                    using (var shaOut = SHA256.Create())
                    using (var gz = new GZipStream(patchFs, CompressionMode.Decompress, leaveOpen: true))
                    using (var br = new BinaryReader(gz, Encoding.UTF8, leaveOpen: true))
                    {
                        while (true)
                        {
                            byte op = br.ReadByte();
                            if (op == OpEnd) break;

                            if (op == OpCopy)
                            {
                                long offset = br.ReadInt64();
                                int len = br.ReadInt32();
                                if (offset < 0 || len < 0 || offset + len > hdr.BaseLength)
                                {
                                    error = "Lệnh COPY trong bản vá vượt giới hạn.";
                                    return false;
                                }
                                baseFs.Seek(offset, SeekOrigin.Begin);
                                int rem = len;
                                while (rem > 0)
                                {
                                    int want = Math.Min(rem, copyBuf.Length);
                                    int got = baseFs.Read(copyBuf, 0, want);
                                    if (got <= 0)
                                    {
                                        error = "Đọc thiếu dữ liệu từ gói gốc.";
                                        return false;
                                    }
                                    outFs.Write(copyBuf, 0, got);
                                    shaOut.TransformBlock(copyBuf, 0, got, null, 0);
                                    rem -= got;
                                    writtenTotal += got;
                                }
                            }
                            else if (op == OpInsert)
                            {
                                int len = br.ReadInt32();
                                if (len < 0)
                                {
                                    error = "Lệnh INSERT không hợp lệ.";
                                    return false;
                                }
                                int rem = len;
                                while (rem > 0)
                                {
                                    int want = Math.Min(rem, copyBuf.Length);
                                    int got = br.Read(copyBuf, 0, want);
                                    if (got <= 0)
                                    {
                                        error = "Bản vá bị cắt cụt giữa chừng.";
                                        return false;
                                    }
                                    outFs.Write(copyBuf, 0, got);
                                    shaOut.TransformBlock(copyBuf, 0, got, null, 0);
                                    rem -= got;
                                    writtenTotal += got;
                                }
                            }
                            else
                            {
                                error = "Mã lệnh bản vá không xác định: " + op;
                                return false;
                            }

                            if (progressCallback != null && hdr.TargetLength > 0)
                                progressCallback((float)((double)writtenTotal / hdr.TargetLength));
                        }

                        shaOut.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                        outFs.Flush();

                        if (writtenTotal != hdr.TargetLength || !BytesEqual(shaOut.Hash, hdr.TargetSha256))
                        {
                            error = "Gói sau khi ghép không khớp mã SHA-256 (tự chuyển sang tải bản đầy đủ).";
                            return false;
                        }
                    }
                }

                progressCallback?.Invoke(1f);
                return true;
            }
            catch (Exception ex)
            {
                error = "Lỗi ghép bản vá: " + ex.Message;
                try { if (File.Exists(targetOutputPath)) File.Delete(targetOutputPath); } catch { }
                return false;
            }
        }

        private static PatchHeader ReadHeaderFromReader(BinaryReader br)
        {
            if (br.BaseStream.Length - br.BaseStream.Position < 88) return null;
            byte[] m = br.ReadBytes(8);
            if (!BytesEqual(m, Magic)) return null;
            long baseLen = br.ReadInt64();
            long targetLen = br.ReadInt64();
            byte[] baseSha = br.ReadBytes(32);
            byte[] targetSha = br.ReadBytes(32);
            if (baseLen < 0 || targetLen < 0 || baseSha.Length != 32 || targetSha.Length != 32) return null;
            return new PatchHeader
            {
                BaseLength = baseLen,
                TargetLength = targetLen,
                BaseSha256 = baseSha,
                TargetSha256 = targetSha
            };
        }

        private static byte[] ComputeSha256(byte[] data)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(data);
        }

        private static uint ComputeAdler32(byte[] buf, int offset, int length, out uint aOut, out uint bOut)
        {
            uint a = 1;
            uint b = 0;
            int end = offset + length;
            for (int i = offset; i < end; i++)
            {
                a += buf[i];
                if (a >= ModAdler) a -= ModAdler;
                b += a;
                if (b >= ModAdler) b -= ModAdler;
            }
            aOut = a;
            bOut = b;
            return (b << 16) | a;
        }

        private static bool RegionEquals(byte[] a, int aOff, byte[] b, int bOff, int len)
        {
            for (int i = 0; i < len; i++)
            {
                if (a[aOff + i] != b[bOff + i]) return false;
            }
            return true;
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }
}
