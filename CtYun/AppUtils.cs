using System.Security.Cryptography;
using System.Text;

namespace CtYun;

internal static class AppUtils
{
    public static bool IsRunningInContainer()
    {
        return File.Exists("/.dockerenv");
    }

    public static string GenerateRandomString(int length)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        using var rng = RandomNumberGenerator.Create();
        var data = new byte[length];
        rng.GetBytes(data);

        var result = new char[length];
        for (int i = 0; i < length; i++)
        {
            result[i] = chars[data[i] % chars.Length];
        }

        return new string(result);
    }

    public static string ComputeSha256Hash(string rawData)
    {
        if (rawData == null)
        {
            return string.Empty;
        }

        var bytes = Encoding.UTF8.GetBytes(rawData);
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(bytes);
        return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
    }
}
