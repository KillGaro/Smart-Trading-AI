using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartTrading.Security;

/// <summary>
/// Stores Dzengi API credentials encrypted for the current Windows user.
/// The credentials are never written as plaintext to disk.
/// </summary>
internal static class DzengiCredentialStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SmartTradingAI.Dzengi.Credentials.v1");

    private static string StorageDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SmartTradingAI");

    private static string StoragePath => Path.Combine(StorageDirectory, "dzengi.credentials");

    public static bool Exists => File.Exists(StoragePath);

    public static void Save(string apiKey, string apiSecret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiSecret);

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(new CredentialPayload(apiKey, apiSecret));
        byte[]? encrypted = null;
        var temporaryPath = StoragePath + ".tmp";

        try
        {
            encrypted = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(StorageDirectory);
            File.WriteAllBytes(temporaryPath, encrypted);

            if (File.Exists(StoragePath))
                File.Replace(temporaryPath, StoragePath, null);
            else
                File.Move(temporaryPath, StoragePath);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (encrypted is not null)
                CryptographicOperations.ZeroMemory(encrypted);
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public static void Delete()
    {
        if (File.Exists(StoragePath))
            File.Delete(StoragePath);
    }

    // Reserved for the authenticated Dzengi API client. Do not expose secrets in UI or logs.
    internal static (string ApiKey, string ApiSecret) Load()
    {
        var encrypted = File.ReadAllBytes(StoragePath);
        byte[]? plaintext = null;

        try
        {
            plaintext = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            var payload = JsonSerializer.Deserialize<CredentialPayload>(plaintext)
                ?? throw new InvalidDataException("Stored Dzengi credentials are invalid.");

            if (string.IsNullOrWhiteSpace(payload.ApiKey) || string.IsNullOrWhiteSpace(payload.ApiSecret))
                throw new InvalidDataException("Stored Dzengi credentials are incomplete.");

            return (payload.ApiKey, payload.ApiSecret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encrypted);
            if (plaintext is not null)
                CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private sealed record CredentialPayload(string ApiKey, string ApiSecret);
}
