using System.Security.Cryptography;
using System.Text;

using Konscious.Security.Cryptography;

namespace ChatApi.Application;

/// <summary>
///  Хеширование и проверка паролей операторов через Argon2id.
/// </summary>
public sealed class PasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int MemorySize = 19456;
    private const int Iterations = 2;
    private const int Parallelism = 1;

    public string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Derive(password, salt, MemorySize, Iterations, Parallelism, HashSize);
        return $"argon2id${MemorySize}${Iterations}${Parallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string encoded)
    {
        string[] parts = encoded.Split('$');
        if (parts.Length != 6 || parts[0] != "argon2id")
        {
            return false;
        }

        if (!int.TryParse(parts[1], out int memory)
            || !int.TryParse(parts[2], out int iterations)
            || !int.TryParse(parts[3], out int parallelism))
        {
            return false;
        }

        try
        {
            byte[] salt = Convert.FromBase64String(parts[4]);
            byte[] expected = Convert.FromBase64String(parts[5]);
            byte[] actual = Derive(password, salt, memory, iterations, parallelism, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Derive(
        string password,
        byte[] salt,
        int memorySize,
        int iterations,
        int parallelism,
        int outputLength)
    {
        using Argon2id argon = new(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memorySize,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon.GetBytes(outputLength);
    }
}