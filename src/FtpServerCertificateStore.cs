using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PowerFTP
{
    /// <summary>
    /// Creates and caches the self-signed certificate used by Serve mode's explicit FTPS
    /// listener. The PFX is protected with Windows DPAPI for the current user.
    /// </summary>
    public static class FtpServerCertificateStore
    {
        public const string CertificateFileName = "serve-certificate.dpapi";

        public static string GetCertificatePath(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("A data directory is required.", "dataDirectory");
            return Path.Combine(Path.GetFullPath(dataDirectory), CertificateFileName);
        }

        public static X509Certificate2 LoadOrCreate(string dataDirectory)
        {
            string path = GetCertificatePath(dataDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            if (File.Exists(path))
            {
                try
                {
                    string protectedText = File.ReadAllText(path, new UTF8Encoding(false));
                    string base64 = Storage.Unprotect(protectedText);
                    if (!string.IsNullOrEmpty(base64))
                    {
                        byte[] existingPfx = Convert.FromBase64String(base64);
                        X509Certificate2 existing = new X509Certificate2(existingPfx, "",
                            X509KeyStorageFlags.UserKeySet);
                        if (existing.HasPrivateKey
                            && existing.NotBefore.ToUniversalTime() <= DateTime.UtcNow.AddMinutes(5)
                            && existing.NotAfter.ToUniversalTime() > DateTime.UtcNow.AddDays(30))
                        {
                            return existing;
                        }
                        existing.Dispose();
                    }
                }
                catch
                {
                    // A corrupt or unreadable cache should not prevent Serve from starting.
                }
            }

            byte[] generatedPfx = CreateSelfSignedPfx();
            try
            {
                string protectedText = Storage.Protect(Convert.ToBase64String(generatedPfx));
                WriteAtomic(path, protectedText);
            }
            catch
            {
                // Serving can continue with the in-memory certificate even when the
                // cache cannot be written.
            }
            X509Certificate2 loaded = new X509Certificate2(generatedPfx, "", X509KeyStorageFlags.UserKeySet);
            if (!loaded.HasPrivateKey)
            {
                loaded.Dispose();
                throw new CryptographicException("The generated certificate has no private key.");
            }
            return loaded;
        }

        private static byte[] CreateSelfSignedPfx()
        {
            CspParameters parameters = new CspParameters();
            parameters.KeyContainerName = "PowerFTP-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            parameters.Flags = CspProviderFlags.NoPrompt;
            parameters.KeyNumber = 1;
            RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048, parameters);
            try
            {
                DateTime now = DateTime.UtcNow;
                byte[] certificateDer = BuildCertificate(rsa, now.AddDays(-1), now.AddYears(5));
                using (X509Certificate2 certificate = new X509Certificate2(certificateDer))
                {
                    certificate.PrivateKey = rsa;
                    return certificate.Export(X509ContentType.Pfx, "");
                }
            }
            finally
            {
                try { rsa.PersistKeyInCsp = false; } catch { }
                try { rsa.Dispose(); } catch { }
            }
        }

        private static byte[] BuildCertificate(RSA rsa, DateTime notBefore, DateTime notAfter)
        {
            RSAParameters parameters = rsa.ExportParameters(false);
            byte[] serial = new byte[16];
            using (RNGCryptoServiceProvider random = new RNGCryptoServiceProvider())
            {
                random.GetBytes(serial);
            }
            serial[0] &= 0x7F;
            bool allZero = true;
            for (int i = 0; i < serial.Length; i++)
            {
                if (serial[i] != 0)
                {
                    allZero = false;
                    break;
                }
            }
            if (allZero) serial[serial.Length - 1] = 1;

            byte[] signatureAlgorithm = Sequence(Oid("1.2.840.113549.1.1.11"), Null());
            byte[] name = BuildName();
            byte[] validity = Sequence(Time(notBefore), Time(notAfter));
            byte[] publicKeyInfo = Sequence(
                Sequence(Oid("1.2.840.113549.1.1.1"), Null()),
                BitString(Sequence(Integer(parameters.Modulus), Integer(parameters.Exponent)), 0));
            byte[] extensions = BuildExtensions();
            byte[] tbsCertificate = Sequence(
                Context(0, Integer(new byte[] { 2 })),
                Integer(serial),
                signatureAlgorithm,
                name,
                validity,
                name,
                publicKeyInfo,
                Context(3, extensions));
            byte[] signature = rsa.SignData(tbsCertificate, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return Sequence(tbsCertificate, signatureAlgorithm, BitString(signature, 0));
        }

        private static byte[] BuildName()
        {
            return Sequence(
                Set(Sequence(Oid("2.5.4.3"), Utf8String("PowerFTP Serve"))),
                Set(Sequence(Oid("2.5.4.10"), Utf8String("PowerFTP"))));
        }

        private static byte[] BuildExtensions()
        {
            List<byte[]> extensions = new List<byte[]>();
            extensions.Add(Extension("2.5.29.19", true, Sequence(Boolean(true))));
            // digitalSignature + keyEncipherment + keyCertSign
            extensions.Add(Extension("2.5.29.15", true, BitString(new byte[] { 0xA4 }, 2)));
            extensions.Add(Extension("2.5.29.37", false, Sequence(Oid("1.3.6.1.5.5.7.3.1"))));

            List<byte[]> names = new List<byte[]>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddDnsName(names, seen, "localhost");
            AddDnsName(names, seen, Environment.MachineName);
            try
            {
                IPGlobalProperties properties = IPGlobalProperties.GetIPGlobalProperties();
                string domain = properties.DomainName;
                if (!string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(Environment.MachineName))
                {
                    AddDnsName(names, seen, Environment.MachineName + "." + domain);
                }
            }
            catch
            {
            }

            bool hasLoopback = false;
            List<string> addresses = FtpServerNetwork.GetLocalIPv4Addresses();
            for (int i = 0; i < addresses.Count; i++)
            {
                IPAddress address;
                if (!IPAddress.TryParse(addresses[i], out address)) continue;
                if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                if (IPAddress.IsLoopback(address)) hasLoopback = true;
                AddIpName(names, seen, address);
            }
            if (!hasLoopback) AddIpName(names, seen, IPAddress.Parse("127.0.0.1"));
            if (names.Count > 0)
            {
                extensions.Add(Extension("2.5.29.17", false, Sequence(names.ToArray())));
            }
            return Sequence(extensions.ToArray());
        }

        private static void AddDnsName(List<byte[]> names, HashSet<string> seen, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            for (int i = 0; i < name.Length; i++)
            {
                if (name[i] < 32 || name[i] > 126) return;
            }
            if (!seen.Add("dns:" + name.ToLowerInvariant())) return;
            names.Add(Encode(0x82, Encoding.ASCII.GetBytes(name)));
        }

        private static void AddIpName(List<byte[]> names, HashSet<string> seen, IPAddress address)
        {
            if (address == null) return;
            string key = "ip:" + address.ToString();
            if (!seen.Add(key)) return;
            names.Add(Encode(0x87, address.GetAddressBytes()));
        }

        private static byte[] Extension(string oid, bool critical, byte[] value)
        {
            if (critical)
            {
                return Sequence(Oid(oid), Boolean(true), OctetString(value));
            }
            return Sequence(Oid(oid), OctetString(value));
        }

        private static byte[] Time(DateTime value)
        {
            DateTime utc = value.ToUniversalTime();
            if (utc.Year >= 1950 && utc.Year <= 2049)
            {
                return Encode(0x17, Encoding.ASCII.GetBytes(utc.ToString("yyMMddHHmmss'Z'", CultureInfo.InvariantCulture)));
            }
            return Encode(0x18, Encoding.ASCII.GetBytes(utc.ToString("yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture)));
        }

        private static byte[] Integer(int value)
        {
            if (value == 0) return Encode(0x02, new byte[] { 0 });
            byte[] bytes = BitConverter.GetBytes(value);
            if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
            int start = 0;
            while (start < bytes.Length - 1 && bytes[start] == 0) start++;
            byte[] data = new byte[bytes.Length - start];
            Buffer.BlockCopy(bytes, start, data, 0, data.Length);
            return Integer(data);
        }

        private static byte[] Integer(byte[] unsignedBigEndian)
        {
            if (unsignedBigEndian == null || unsignedBigEndian.Length == 0) return Encode(0x02, new byte[] { 0 });
            int start = 0;
            while (start < unsignedBigEndian.Length - 1 && unsignedBigEndian[start] == 0) start++;
            int length = unsignedBigEndian.Length - start;
            bool needPad = (unsignedBigEndian[start] & 0x80) != 0;
            byte[] content = new byte[length + (needPad ? 1 : 0)];
            Buffer.BlockCopy(unsignedBigEndian, start, content, needPad ? 1 : 0, length);
            return Encode(0x02, content);
        }

        private static byte[] Boolean(bool value)
        {
            return Encode(0x01, new byte[] { value ? (byte)0xFF : (byte)0x00 });
        }

        private static byte[] Null()
        {
            return new byte[] { 0x05, 0x00 };
        }

        private static byte[] OctetString(byte[] value)
        {
            return Encode(0x04, value);
        }

        private static byte[] BitString(byte[] value, int unusedBits)
        {
            byte[] content = new byte[value.Length + 1];
            content[0] = (byte)unusedBits;
            Buffer.BlockCopy(value, 0, content, 1, value.Length);
            return Encode(0x03, content);
        }

        private static byte[] Utf8String(string value)
        {
            return Encode(0x0C, Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static byte[] Oid(string value)
        {
            string[] parts = value.Split('.');
            if (parts.Length < 2) throw new ArgumentException("An OID needs at least two components.", "value");
            List<byte> content = new List<byte>();
            int first = int.Parse(parts[0], CultureInfo.InvariantCulture);
            int second = int.Parse(parts[1], CultureInfo.InvariantCulture);
            content.Add((byte)(first * 40 + second));
            for (int i = 2; i < parts.Length; i++)
            {
                ulong number = ulong.Parse(parts[i], CultureInfo.InvariantCulture);
                List<byte> chunk = new List<byte>();
                do
                {
                    chunk.Add((byte)(number & 0x7F));
                    number >>= 7;
                }
                while (number > 0);
                for (int j = chunk.Count - 1; j >= 0; j--)
                {
                    content.Add((byte)(j > 0 ? (chunk[j] | 0x80) : chunk[j]));
                }
            }
            return Encode(0x06, content.ToArray());
        }

        private static byte[] Context(int tagNumber, byte[] content)
        {
            return Encode(0xA0 + tagNumber, content);
        }

        private static byte[] Sequence(params byte[][] items)
        {
            return Encode(0x30, Concat(items));
        }

        private static byte[] Set(params byte[][] items)
        {
            return Encode(0x31, Concat(items));
        }

        private static byte[] Concat(byte[][] items)
        {
            int length = 0;
            for (int i = 0; i < items.Length; i++) length += items[i].Length;
            byte[] result = new byte[length];
            int offset = 0;
            for (int i = 0; i < items.Length; i++)
            {
                Buffer.BlockCopy(items[i], 0, result, offset, items[i].Length);
                offset += items[i].Length;
            }
            return result;
        }

        private static byte[] Encode(int tag, byte[] content)
        {
            int length = content.Length;
            byte[] header;
            if (length < 128)
            {
                header = new byte[] { (byte)tag, (byte)length };
            }
            else if (length < 256)
            {
                header = new byte[] { (byte)tag, 0x81, (byte)length };
            }
            else if (length < 65536)
            {
                header = new byte[] { (byte)tag, 0x82, (byte)(length >> 8), (byte)length };
            }
            else
            {
                header = new byte[] { (byte)tag, 0x83, (byte)(length >> 16), (byte)(length >> 8), (byte)length };
            }
            byte[] result = new byte[header.Length + content.Length];
            Buffer.BlockCopy(header, 0, result, 0, header.Length);
            Buffer.BlockCopy(content, 0, result, header.Length, content.Length);
            return result;
        }

        private static void WriteAtomic(string path, string content)
        {
            string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temp, path, null);
                        return;
                    }
                    catch
                    {
                        try { File.Delete(path); } catch { }
                    }
                }
                File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }
    }
}
