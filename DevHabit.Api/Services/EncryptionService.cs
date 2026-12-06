using System.Security.Cryptography;

using DevHabit.Api.Settings;

using Microsoft.Extensions.Options;

namespace DevHabit.Api.Services;

public sealed class EncryptionService(IOptions<EncryptionOptions> options)
{
    // Initialization vector, add sort of random to encryption process
    private const int IvSize = 16;
    private readonly byte[] _masterKey = Convert.FromBase64String(options.Value.Key);

    /// <summary>
    ///     Encrypts a plain-text value using AES-CBC with a random Initialization Vector (IV).
    ///     Output format (Base64-encoded): [16-byte IV][Encrypted Ciphertext].
    /// </summary>
    /// <param name="plainText">The sensitive plain text to encrypt (e.g., an access token).</param>
    /// <returns>A Base64-encoded string containing both the IV and the encrypted data.</returns>
    public string Encrypt(string plainText)
    {
        try
        {
            // 1. Configure AES-CBC with the shared master key and a fresh random 16-byte IV
            //    so encrypting the same text twice always produces different ciphertext.
            using Aes aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = _masterKey;
            aes.IV = RandomNumberGenerator.GetBytes(IvSize);

            // 2. Store the 16-byte IV at the beginning of the stream so Decrypt() can read it later.
            //    The IV is not secret; it only needs to be unique per encryption.
            using MemoryStream memoryStream = new();
            memoryStream.Write(aes.IV, 0, IvSize);

            // 3. Encrypt the text and close the stream so all encrypted bytes are written before reading.
            using (ICryptoTransform encryptor = aes.CreateEncryptor(aes.Key, aes.IV))
            using (CryptoStream cryptoStream = new(memoryStream, encryptor, CryptoStreamMode.Write))
            using (StreamWriter streamWriter = new(cryptoStream))
            {
                streamWriter.Write(plainText);
            } // <-- THIS closing brace automatically flushes and closes all 3 streams!

            // 4. Return [IV + Ciphertext] as a database-safe Base64 string.
            return Convert.ToBase64String(memoryStream.ToArray());
        }
        catch (CryptographicException e)
        {
            throw new CryptographicException("Encryption failed", e);
        }
    }


    /// <summary>
    ///     Decrypts a Base64-encoded string produced by <see cref="Encrypt" />.
    ///     Expected input format (Base64-encoded): [16-byte IV][Encrypted Ciphertext].
    /// </summary>
    /// <param name="cipherText">The Base64-encoded ciphertext to decrypt.</param>
    /// <returns>The original plain-text string.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the ciphertext format is invalid or decryption fails.</exception>
    public string Decrypt(string cipherText)
    {
        try
        {
            // 1. Decode the Base64 string back into raw bytes and verify it contains at least the 16-byte IV.
            byte[] cipherData = Convert.FromBase64String(cipherText);

            if (cipherData.Length < IvSize)
            {
                throw new InvalidOperationException("Invalid cipher text format.");
            }

            // 2. Split the byte array into the leading 16-byte IV and the encrypted payload.
            byte[] iv = new byte[IvSize];
            byte[] encryptedData = new byte[cipherData.Length - IvSize];

            Buffer.BlockCopy(cipherData, 0, iv, 0, IvSize);
            Buffer.BlockCopy(cipherData, IvSize, encryptedData, 0, encryptedData.Length);

            // 3. Configure AES-CBC with the same master key and the extracted IV.
            using Aes aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = _masterKey;
            aes.IV = iv;

            // 4. Pipe the encrypted bytes through CryptoStream to decrypt and return the plain text.
            using MemoryStream memoryStream = new(encryptedData);
            using ICryptoTransform decryptor = aes.CreateDecryptor();
            using CryptoStream cryptoStream = new(memoryStream, decryptor, CryptoStreamMode.Read);
            using StreamReader streamReader = new(cryptoStream);

            return streamReader.ReadToEnd();
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException("Failed to decrypt cipher text.", ex);
        }
    }
}