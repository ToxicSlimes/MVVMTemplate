using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Core.Infrastructure.Services.Cache
{
    internal sealed class DiskCacheCodec
    {
        private readonly byte[] _encryptionKey;
        private const string EncryptionSalt = "MVVM_Cache_Salt_v1";

        internal DiskCacheCodec()
        {
            _encryptionKey = DeriveEncryptionKey();
        }

        internal (string encryptedBase64, string ivBase64) Encrypt(string plainText)
        {
            using (var aes = Aes.Create())
            {
                aes.Key = _encryptionKey;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.GenerateIV();

                using (var encryptor = aes.CreateEncryptor())
                {
                    var plainBytes = Encoding.UTF8.GetBytes(plainText);
                    var encryptedBytes = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

                    return (Convert.ToBase64String(encryptedBytes), Convert.ToBase64String(aes.IV));
                }
            }
        }

        internal string Decrypt(string encryptedBase64, string ivBase64)
        {
            using (var aes = Aes.Create())
            {
                aes.Key = _encryptionKey;
                aes.IV = Convert.FromBase64String(ivBase64);
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                using (var decryptor = aes.CreateDecryptor())
                {
                    var encryptedBytes = Convert.FromBase64String(encryptedBase64);
                    var plainBytes = decryptor.TransformFinalBlock(encryptedBytes, 0, encryptedBytes.Length);

                    return Encoding.UTF8.GetString(plainBytes);
                }
            }
        }

        internal static string ComputeHash(string input)
        {
            using (var sha256 = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(input);
                var hashBytes = sha256.ComputeHash(bytes);
                var sb = new StringBuilder(hashBytes.Length * 2);
                foreach (var b in hashBytes)
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static byte[] DeriveEncryptionKey()
        {
            var source = SystemInfo.deviceUniqueIdentifier + EncryptionSalt;
            using (var sha256 = SHA256.Create())
            {
                return sha256.ComputeHash(Encoding.UTF8.GetBytes(source));
            }
        }
    }
}
