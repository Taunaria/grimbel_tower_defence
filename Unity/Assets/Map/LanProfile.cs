using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Grimbel.Map
{
    // One local key per OS profile. Only the public modulus travels over LAN.
    internal sealed class LanProfile
    {
        readonly byte[] key;
        public readonly string PublicKey, Id;

        public LanProfile(string path = null)
        {
            using var rsa = Provider();
            if (path != null && File.Exists(path))
            {
                key = File.ReadAllBytes(path);
                if (key.Length != 1172 || key[0] != 7) throw new InvalidDataException();
                rsa.ImportCspBlob(key);
                if (rsa.PublicOnly || rsa.KeySize != 2048) throw new InvalidDataException();
            }
            else
            {
                key = rsa.ExportCspBlob(true);
                if (path != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string temp = path + "." + Guid.NewGuid().ToString("N");
                    try
                    {
                        using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX || UNITY_STANDALONE_LINUX
                            if (chmod(temp,384) != 0) throw new IOException();
#elif NET10_0_OR_GREATER
                            if (!OperatingSystem.IsWindows())
                                File.SetUnixFileMode(temp,UnixFileMode.UserRead | UnixFileMode.UserWrite);
#endif
                            stream.Write(key,0,key.Length);
                            stream.Flush(true);
                        }
                        File.Move(temp,path);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            }
            var parameters = rsa.ExportParameters(false);
            if (Convert.ToBase64String(parameters.Exponent) != "AQAB") throw new InvalidDataException();
            PublicKey = Convert.ToBase64String(parameters.Modulus);
            Id = Fingerprint(parameters.Modulus);
        }

#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX || UNITY_STANDALONE_LINUX
        [System.Runtime.InteropServices.DllImport("libc")]
        static extern int chmod(string path, int mode);
#endif
        static RSACryptoServiceProvider Provider() => new(2048) { PersistKeyInCsp = false };

        static string Fingerprint(byte[] modulus)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(modulus)).Replace("-","");
        }

        public static string Nonce()
        {
            byte[] data = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(data);
            return Convert.ToBase64String(data);
        }

        static byte[] Payload(string nonce,string join) =>
            Encoding.UTF8.GetBytes("GTD/LAN/admission/v1|" + nonce + "|" + join);

        public string Sign(string nonce,string join)
        {
            using var rsa = Provider();
            rsa.ImportCspBlob(key);
            return Convert.ToBase64String(rsa.SignData(Payload(nonce,join),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }

        public static string Verify(string publicKey,string nonce,string join,string proof)
        {
            var modulus = Convert.FromBase64String(publicKey);
            var signature = Convert.FromBase64String(proof);
            if (modulus.Length != 256 || signature.Length != 256 || modulus[0] < 128 || (modulus[255]&1)==0)
                throw new InvalidDataException();
            using var rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters { Modulus=modulus, Exponent=new byte[]{1,0,1} });
            if (!rsa.VerifyData(Payload(nonce,join),signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                throw new InvalidDataException();
            return Fingerprint(modulus);
        }
    }
}
