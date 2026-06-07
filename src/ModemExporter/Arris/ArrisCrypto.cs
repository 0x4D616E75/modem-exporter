using System.Security.Cryptography;
using System.Text;

namespace ModemExporter.Arris;

public sealed class ArrisCrypto
{
    private const int KeySizeBytes = 16;
    private const int TagSizeBytes = 16;
    private static readonly byte[] AssociatedData = Encoding.ASCII.GetBytes("ARRIS");
    private readonly byte[] _key;
    private readonly byte[] _nonce;

    public ArrisCrypto(string password, string saltHex, string ivHex)
    {
        _nonce = Convert.FromHexString(ivHex);
        _key = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            Convert.FromHexString(saltHex),
            1000,
            HashAlgorithmName.SHA256,
            KeySizeBytes);
    }

    public string EncryptJson(string json)
    {
        var plaintext = Encoding.UTF8.GetBytes(json);
        var tag = ComputeAuthenticationTag(plaintext);
        var ciphertext = ApplyCounterMode(plaintext);
        XorWithAuthenticationPad(tag);
        return Convert.ToHexString(ciphertext.Concat(tag).ToArray()).ToLowerInvariant();
    }

    public string DecryptJson(string encryptedHex)
    {
        var encrypted = Convert.FromHexString(encryptedHex);
        if (encrypted.Length < TagSizeBytes)
        {
            throw new InvalidOperationException("Encrypted modem response is shorter than the authentication tag.");
        }

        var ciphertext = encrypted[..^TagSizeBytes];
        var tag = encrypted[^TagSizeBytes..];
        XorWithAuthenticationPad(tag);
        var plaintext = ApplyCounterMode(ciphertext);
        var expectedTag = ComputeAuthenticationTag(plaintext);
        if (!CryptographicOperations.FixedTimeEquals(tag, expectedTag))
        {
            throw new CryptographicException("The encrypted modem response authentication tag is invalid.");
        }

        return Encoding.UTF8.GetString(plaintext);
    }

    private byte[] ComputeAuthenticationTag(byte[] plaintext)
    {
        var q = 15 - _nonce.Length;
        var state = EncryptBlock(CreateB0(q, plaintext.Length));

        foreach (var block in Blocks(EncodeAssociatedData()))
        {
            XorInPlace(state, block);
            state = EncryptBlock(state);
        }

        foreach (var block in Blocks(plaintext))
        {
            XorInPlace(state, block);
            state = EncryptBlock(state);
        }

        return state[..TagSizeBytes];
    }

    private byte[] ApplyCounterMode(byte[] input)
    {
        var output = new byte[input.Length];
        var q = 15 - _nonce.Length;
        var offset = 0;
        var counter = 1;

        while (offset < input.Length)
        {
            var streamBlock = EncryptBlock(CreateCounterBlock(q, counter++));
            var length = Math.Min(16, input.Length - offset);
            for (var i = 0; i < length; i++)
            {
                output[offset + i] = (byte)(input[offset + i] ^ streamBlock[i]);
            }

            offset += length;
        }

        return output;
    }

    private void XorWithAuthenticationPad(byte[] tag)
    {
        var q = 15 - _nonce.Length;
        var authenticationPad = EncryptBlock(CreateCounterBlock(q, 0));
        for (var i = 0; i < tag.Length; i++)
        {
            tag[i] ^= authenticationPad[i];
        }
    }

    private byte[] CreateB0(int q, int plaintextLength)
    {
        var block = new byte[16];
        block[0] = (byte)(0x40 | (((TagSizeBytes - 2) / 2) << 3) | (q - 1));
        _nonce.CopyTo(block, 1);
        WriteLength(block, 16 - q, q, plaintextLength);
        return block;
    }

    private byte[] CreateCounterBlock(int q, int counter)
    {
        var block = new byte[16];
        block[0] = (byte)(q - 1);
        _nonce.CopyTo(block, 1);
        WriteLength(block, 16 - q, q, counter);
        return block;
    }

    private static byte[] EncodeAssociatedData()
    {
        var data = new byte[2 + AssociatedData.Length];
        data[0] = (byte)(AssociatedData.Length >> 8);
        data[1] = (byte)AssociatedData.Length;
        AssociatedData.CopyTo(data, 2);
        return data;
    }

    private byte[] EncryptBlock(byte[] block)
    {
        using var aes = Aes.Create();
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.None;
        using var encryptor = aes.CreateEncryptor(_key, null);
        var output = new byte[16];
        var written = encryptor.TransformBlock(block, 0, 16, output, 0);
        if (written != 16)
        {
            throw new CryptographicException("AES block encryption failed.");
        }

        return output;
    }

    private static IEnumerable<byte[]> Blocks(byte[] input)
    {
        for (var offset = 0; offset < input.Length; offset += 16)
        {
            var block = new byte[16];
            var length = Math.Min(16, input.Length - offset);
            Array.Copy(input, offset, block, 0, length);
            yield return block;
        }
    }

    private static void XorInPlace(byte[] target, byte[] source)
    {
        for (var i = 0; i < target.Length; i++)
        {
            target[i] ^= source[i];
        }
    }

    private static void WriteLength(byte[] block, int offset, int lengthBytes, int value)
    {
        for (var i = lengthBytes - 1; i >= 0; i--)
        {
            block[offset + i] = (byte)(value & 0xff);
            value >>= 8;
        }
    }
}
