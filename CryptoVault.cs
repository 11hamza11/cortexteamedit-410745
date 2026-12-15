using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace CortXWinApp {
    public static class CryptoVault {
        private const string ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const string VERIFY_KEY_HASH = "e8b494a3cb2994d628123c45c32c8d4ff2832423d8d83059aa63e1f45cc54d11";
        private const string APP_SALT = "cx_official_master_v7_salt_9f3a";
        private const string KEY_SCOPE = "CORTEX_OFFICIAL_MASTER_V7";
        private const int M = 43;
        private static readonly int[] K_PART = new int[]{ 142, 132, 190, 175, 46, 227, 139, 94, 120, 254, 117, 48, 28, 42, 44, 137, 59, 101, 22, 201, 196, 85, 179, 74, 241, 60, 82, 46, 154, 200, 96, 222 };

        private static byte[] Sha256Bytes(byte[] data) {
            using (var sha = SHA256.Create()) return sha.ComputeHash(data);
        }

        private static bool FixedEquals(byte[] a, byte[] b) {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static string ToHex(byte[] b) {
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        public static byte[] ReadEmbedded(string suffix) {
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in asm.GetManifestResourceNames()) {
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) {
                    using (var s = asm.GetManifestResourceStream(name))
                    using (var ms = new MemoryStream()) {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            throw new FileNotFoundException("Asset missing: " + suffix);
        }

        public static string GetDeviceCode() {
            try {
                string guid = "";
                try {
                    using (var rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography")) {
                        if (rk != null && rk.GetValue("MachineGuid") != null) guid = rk.GetValue("MachineGuid").ToString();
                    }
                } catch {}
                if (string.IsNullOrEmpty(guid)) guid = Environment.MachineName;
                string nonceDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CortXApps");
                Directory.CreateDirectory(nonceDir);
                string noncePath = Path.Combine(nonceDir, "cortexteamedit_cx_nonce.dat");
                string installNonce = "";
                try {
                    if (File.Exists(noncePath)) installNonce = File.ReadAllText(noncePath).Trim();
                    if (string.IsNullOrEmpty(installNonce)) {
                        byte[] rnd = new byte[16];
                        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rnd);
                        installNonce = ToHex(rnd);
                        File.WriteAllText(noncePath, installNonce);
                    }
                } catch { installNonce = "cortexteamedit"; }
                string raw = guid + "|" + Environment.MachineName + "|" + Environment.ProcessorCount + "|cortexteamedit|" + installNonce + "|" + APP_SALT;
                byte[] h = Sha256Bytes(Encoding.UTF8.GetBytes(raw));
                for (int r = 0; r < 3; r++) h = Sha256Bytes(h);
                var sb = new StringBuilder(14);
                for (int i = 0; i < 12; i++) {
                    if (i == 4 || i == 8) sb.Append('-');
                    sb.Append(ALPHABET[h[i] % 32]);
                }
                return sb.ToString();
            } catch { return "WIN0-0000-0000"; }
        }

        private static byte[] DeriveWrapKey(string deviceCode, string expiry) {
            byte[] h = Sha256Bytes(Encoding.UTF8.GetBytes("CX-WRAP-V2|" + deviceCode + "|" + KEY_SCOPE + "|" + expiry + "|" + APP_SALT));
            for (int i = 0; i < 2000; i++) {
                byte[] suf = Encoding.UTF8.GetBytes("|" + i + "|" + deviceCode);
                byte[] comb = new byte[h.Length + suf.Length];
                Buffer.BlockCopy(h, 0, comb, 0, h.Length);
                Buffer.BlockCopy(suf, 0, comb, h.Length, suf.Length);
                h = Sha256Bytes(comb);
            }
            return h;
        }

        private static byte[] B64UrlDecode(string s) {
            string t = s.Replace('-', '+').Replace('_', '/');
            while (t.Length % 4 != 0) t += "=";
            return Convert.FromBase64String(t);
        }

        private static byte[] DecryptAesBytes(byte[] encAll, byte[] aesKey) {
            int macOff = encAll.Length - 32;
            byte[] ivAndCipher = new byte[macOff];
            byte[] fileMac = new byte[32];
            Buffer.BlockCopy(encAll, 0, ivAndCipher, 0, macOff);
            Buffer.BlockCopy(encAll, macOff, fileMac, 0, 32);
            using (var hmac = new HMACSHA256(aesKey)) {
                byte[] calcMac = hmac.ComputeHash(ivAndCipher);
                if (!FixedEquals(calcMac, fileMac)) throw new Exception("ملف التطبيق تالف أو معدل!");
            }
            byte[] iv = new byte[16];
            byte[] cipher = new byte[macOff - 16];
            Buffer.BlockCopy(ivAndCipher, 0, iv, 0, 16);
            Buffer.BlockCopy(ivAndCipher, 16, cipher, 0, cipher.Length);
            using (var aes = Aes.Create()) {
                aes.Key = aesKey; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                using (var dec = aes.CreateDecryptor()) {
                    return dec.TransformFinalBlock(cipher, 0, cipher.Length);
                }
            }
        }

        public static byte[] DecryptBundledBytes(string assetSuffix) {
            byte[] k = new byte[K_PART.Length];
            for (int i = 0; i < K_PART.Length; i++) k[i] = (byte)((K_PART[i] ^ ((M + i * 31) & 0xFF)) & 0xFF);
            try { return DecryptAesBytes(ReadEmbedded(assetSuffix), k); }
            finally { Array.Clear(k, 0, k.Length); }
        }

        private const long BUILD_EPOCH_UTC = 1797303812982L;
        private const long SYRIA_DST_GRACE_MS = 5400000L; // 90 min UTC grace for Syria DST / timezone edge cases
        private const string TRIAL_LIMIT_TYPE = "unlimited";
        private const long TRIAL_LIMIT_VALUE = 3L;

        private static string GetVaultStatePath() {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CortXApps");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "cortexteamedit_vstate.dat");
        }

        private static byte[] DeriveVaultStateKey() {
            string hw = Environment.MachineName + "|" + Environment.UserName + "|" + Environment.ProcessorCount;
            return Sha256Bytes(Encoding.UTF8.GetBytes("CX-VSTATE-V9|" + hw + "|" + APP_SALT + "|" + KEY_SCOPE));
        }

        private static string SignVaultState(long maxUtc, string burned, string actCid, long actEnd, long trStart, long trOpens) {
            string payload = maxUtc + "|" + burned + "|" + actCid + "|" + actEnd + "|" + trStart + "|" + trOpens;
            using (var h = new HMACSHA256(DeriveVaultStateKey())) return ToHex(h.ComputeHash(Encoding.UTF8.GetBytes(payload)));
        }

        private static string ReadShadowReg() {
            try {
                using (var rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\CortXSys")) {
                    return rk != null ? (rk.GetValue("cortexteamedit_m") as string) : null;
                }
            } catch { return null; }
        }

        private static void WriteShadowReg(string raw) {
            try {
                using (var rk = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\CortXSys")) {
                    if (rk != null) rk.SetValue("cortexteamedit_m", raw);
                }
            } catch {}
        }

        private static void ReadVaultState(out long maxUtc, out string burned, out string actCid, out long actEnd, out long trStart, out long trOpens) {
            maxUtc = 0; burned = ""; actCid = ""; actEnd = 0; trStart = 0; trOpens = 0;
            string p = GetVaultStatePath();
            string raw = File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
            string regRaw = ReadShadowReg();
            if (string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(regRaw)) raw = regRaw;
            if (string.IsNullOrEmpty(raw)) return;
            string[] f = raw.Split('|');
            if (f.Length != 7) throw new Exception("تم رصد تلف أو تعديل غير مصرح به في سجل الحماية!");
            maxUtc = long.Parse(f[0]); burned = f[1]; actCid = f[2]; actEnd = long.Parse(f[3]); trStart = long.Parse(f[4]); trOpens = long.Parse(f[5]);
            string expSig = SignVaultState(maxUtc, burned, actCid, actEnd, trStart, trOpens);
            if (!FixedEquals(Encoding.UTF8.GetBytes(expSig), Encoding.UTF8.GetBytes(f[6]))) {
                throw new Exception("تم رصد تعديل غير مصرح به في سجل الحماية!");
            }
            if (!File.Exists(p) && !string.IsNullOrEmpty(regRaw)) {
                try { File.WriteAllText(p, regRaw, Encoding.UTF8); } catch {}
            }
        }

        private static void WriteVaultState(long maxUtc, string burned, string actCid, long actEnd, long trStart, long trOpens) {
            string sig = SignVaultState(maxUtc, burned, actCid, actEnd, trStart, trOpens);
            string raw = maxUtc + "|" + burned + "|" + actCid + "|" + actEnd + "|" + trStart + "|" + trOpens + "|" + sig;
            File.WriteAllText(GetVaultStatePath(), raw, Encoding.UTF8);
            WriteShadowReg(raw);
        }

        public static long GetVerifiedUtcNow() {
            long nowUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (nowUtc < BUILD_EPOCH_UTC - 86400000L) {
                throw new Exception("تاريخ الكمبيوتر قديم وغير صحيح! اضبط الوقت الصحيح للمتابعة.");
            }
            long maxUtc, actEnd, trStart, trOpens;
            string burned, actCid;
            ReadVaultState(out maxUtc, out burned, out actCid, out actEnd, out trStart, out trOpens);
            if (maxUtc > 0 && nowUtc < maxUtc - SYRIA_DST_GRACE_MS) {
                throw new Exception("تم رصد إرجاع ساعة النظام للخلف! أعد ضبط الوقت الصحيح للمتابعة.");
            }
            long eff = Math.Max(nowUtc, maxUtc);
            if (eff > maxUtc) WriteVaultState(eff, burned, actCid, actEnd, trStart, trOpens);
            return eff;
        }

        public static bool CheckBuiltInTrialAllowed() {
            if (TRIAL_LIMIT_TYPE == "unlimited") return true;
            try {
                long nowUtc = GetVerifiedUtcNow();
                long maxUtc, actEnd, trStart, trOpens;
                string burned, actCid;
                ReadVaultState(out maxUtc, out burned, out actCid, out actEnd, out trStart, out trOpens);
                if (trStart == 0) trStart = nowUtc;
                trOpens++;
                WriteVaultState(Math.Max(nowUtc, maxUtc), burned, actCid, actEnd, trStart, trOpens);
                if (TRIAL_LIMIT_TYPE == "opens") return trOpens <= TRIAL_LIMIT_VALUE;
                if (TRIAL_LIMIT_TYPE == "hours") return (nowUtc - trStart) <= (TRIAL_LIMIT_VALUE * 3600000L);
                if (TRIAL_LIMIT_TYPE == "days") return (nowUtc - trStart) <= (TRIAL_LIMIT_VALUE * 86400000L);
                return true;
            } catch { return false; }
        }

        private static long ParseUtcStamp(string s, bool endOfDayIf8) {
            DateTime dt;
            if (s != null && s.Length == 12 && DateTime.TryParseExact(s, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt)) {
                return new DateTimeOffset(dt, TimeSpan.Zero).ToUnixTimeMilliseconds();
            }
            if (s != null && s.Length == 8 && DateTime.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt)) {
                return new DateTimeOffset(dt, TimeSpan.Zero).ToUnixTimeMilliseconds() + (endOfDayIf8 ? 86399000L : 0L);
            }
            throw new Exception("صيغة التاريخ في الرمز غير صالحة.");
        }

        private static byte[] DeriveUniversalWrapKey(string seed) {
            byte[] st = Sha256Bytes(Encoding.UTF8.GetBytes(seed));
            byte[] sb = Encoding.UTF8.GetBytes(APP_SALT);
            for (int i = 0; i < 2000; i++) {
                byte[] comb = new byte[st.Length + sb.Length];
                Buffer.BlockCopy(st, 0, comb, 0, st.Length);
                Buffer.BlockCopy(sb, 0, comb, st.Length, sb.Length);
                st = Sha256Bytes(comb);
            }
            return st;
        }

        public static byte[] VerifyAndDecryptPaidBytes(string token, out long remDays) {
            remDays = -1;
            if (string.IsNullOrWhiteSpace(token)) throw new Exception("الرجاء إدخال رمز التفعيل.");
            string clean = token.Trim().Replace(" ", "").Replace("\n", "").Replace("\r", "").Replace("\t", "");
            var parts = clean.Split('.');
            string kind = parts.Length > 0 ? parts[0] : "";
            long nowUtc = GetVerifiedUtcNow();

            byte[] wrapKey, wrapped;
            string macMsg, macB64;

            if (kind == "CX2" && parts.Length == 4) {
                string exp = parts[1], wrappedB64 = parts[2];
                macB64 = parts[3];
                if (exp != "LIFETIME") {
                    long expUtc = ParseUtcStamp(exp, true);
                    if (nowUtc > expUtc) throw new Exception("انتهت صلاحية اشتراكك — تواصل معنا للتجديد.");
                    remDays = Math.Max(0, (expUtc - nowUtc) / 86400000L);
                }
                string dev = GetDeviceCode();
                wrapped = B64UrlDecode(wrappedB64);
                wrapKey = DeriveWrapKey(dev, exp);
                macMsg = "CX2|" + dev + "|" + KEY_SCOPE + "|" + exp + "|" + wrappedB64;
            } else if (kind == "CX3U" && parts.Length == 5) {
                string cid = parts[1], durHStr = parts[2], wrappedB64 = parts[3];
                macB64 = parts[4];
                long durH = long.Parse(durHStr);
                if (durH < 1 || durH > 87600) throw new Exception("مدة التجربة غير صالحة.");
                wrapped = B64UrlDecode(wrappedB64);
                wrapKey = DeriveUniversalWrapKey("CX3U|" + KEY_SCOPE + "|" + cid + "|" + durHStr + "|" + APP_SALT);
                macMsg = "CX3U|" + KEY_SCOPE + "|" + cid + "|" + durHStr + "|" + wrappedB64;
            } else if (kind == "CX3W" && parts.Length == 5) {
                string sUtcStr = parts[1], eUtcStr = parts[2], wrappedB64 = parts[3];
                macB64 = parts[4];
                long sUtc = ParseUtcStamp(sUtcStr, false);
                long eUtc = ParseUtcStamp(eUtcStr, true);
                if (nowUtc < sUtc) throw new Exception("لم يبدأ وقت هذا الكود بعد!");
                if (nowUtc > eUtc) throw new Exception("انتهت الصلاحية الزمنية لهذا الكود.");
                remDays = Math.Max(0, (eUtc - nowUtc) / 86400000L);
                wrapped = B64UrlDecode(wrappedB64);
                wrapKey = DeriveUniversalWrapKey("CX3W|" + KEY_SCOPE + "|" + sUtcStr + "|" + eUtcStr + "|" + APP_SALT);
                macMsg = "CX3W|" + KEY_SCOPE + "|" + sUtcStr + "|" + eUtcStr + "|" + wrappedB64;
            } else {
                throw new Exception("صيغة رمز التفعيل غير صحيحة (يجب أن يبدأ بـ CX2 أو CX3U أو CX3W).");
            }

            if (wrapped.Length != 32) throw new Exception("رمز التفعيل تالف.");
            byte[] aesKey = new byte[32];
            try {
                for (int i = 0; i < 32; i++) aesKey[i] = (byte)(wrapped[i] ^ wrapKey[i]);
                using (var ms = new MemoryStream()) {
                    byte[] p1 = Encoding.UTF8.GetBytes("CX-VERIFY-V2|");
                    byte[] p2 = Encoding.UTF8.GetBytes("|" + APP_SALT);
                    ms.Write(p1, 0, p1.Length);
                    ms.Write(aesKey, 0, aesKey.Length);
                    ms.Write(p2, 0, p2.Length);
                    string candHash = ToHex(Sha256Bytes(ms.ToArray()));
                    if (candHash != VERIFY_KEY_HASH) throw new Exception("رمز التفعيل غير صالح أو مخصص لجهاز آخر!");
                }
                using (var hmac = new HMACSHA256(aesKey)) {
                    byte[] expMac = hmac.ComputeHash(Encoding.UTF8.GetBytes(macMsg));
                    byte[] expMac16 = new byte[16];
                    Buffer.BlockCopy(expMac, 0, expMac16, 0, 16);
                    if (!FixedEquals(expMac16, B64UrlDecode(macB64))) throw new Exception("توقيع رمز التفعيل غير صالح!");
                }
                if (kind == "CX3U") {
                    string cid = parts[1];
                    long durH = long.Parse(parts[2]);
                    string hw = Environment.MachineName + "|" + Environment.UserName + "|" + Environment.ProcessorCount;
                    string burnId = ToHex(Sha256Bytes(Encoding.UTF8.GetBytes(hw + "|" + KEY_SCOPE + "|" + cid))).Substring(0, 16);
                    long maxUtc, actEnd, trStart, trOpens;
                    string burned, actCid;
                    ReadVaultState(out maxUtc, out burned, out actCid, out actEnd, out trStart, out trOpens);
                    maxUtc = Math.Max(nowUtc, maxUtc);
                    if (("," + burned + ",").Contains("," + burnId + ",")) {
                        throw new Exception("تم استخدام كود التجربة هذا مسبقاً على جهازك ولا يمكن إعادة استخدامه أبداً!");
                    }
                    if (actCid == burnId && actEnd > 0) {
                        if (nowUtc > actEnd) {
                            string newBurned = string.IsNullOrEmpty(burned) ? burnId : (burned + "," + burnId);
                            WriteVaultState(maxUtc, newBurned, "", 0, trStart, trOpens);
                            throw new Exception("انتهت مدة كود التجربة وتم حرقه نهائياً على هذا الجهاز!");
                        }
                        remDays = Math.Max(0, (actEnd - nowUtc) / 86400000L);
                    } else {
                        string newBurned = burned;
                        if (!string.IsNullOrEmpty(actCid) && !("," + newBurned + ",").Contains("," + actCid + ",")) {
                            newBurned = string.IsNullOrEmpty(newBurned) ? actCid : (newBurned + "," + actCid);
                        }
                        long newEnd = nowUtc + (durH * 3600000L);
                        WriteVaultState(maxUtc, newBurned, burnId, newEnd, trStart, trOpens);
                        remDays = Math.Max(0, durH / 24L);
                    }
                }
                return DecryptAesBytes(ReadEmbedded("m_09e722.bin"), aesKey);
            } finally {
                Array.Clear(wrapKey, 0, wrapKey.Length);
                Array.Clear(aesKey, 0, aesKey.Length);
            }
        }
    }
}
