using System.Security.Cryptography;

namespace Roco;

/// <summary>bundle 里 TextAsset 加解密用的固定密钥，decrypt 和 encrypt 共用一份。</summary>
internal static class BundleCrypto
{
    const string KeyBase64 = "rT8Pie5RxTdzHxeW91xxhAFhdW2g1IbJ";
    const string IvBase64 = "TkCziuvxqFMSLF+tzKNoXQ==";
    const int BlockSize = 16;

    public static Aes CreateAes()
    {
        var aes = Aes.Create();
        aes.Key = Convert.FromBase64String(KeyBase64);
        aes.IV = Convert.FromBase64String(IvBase64);
        return aes;
    }

    /// <summary>
    /// 解密一个 TextAsset 的 m_Script（AES-192-CBC）。长度必须是块大小的整数倍；末尾是合法的 PKCS7 填充就去掉，
    /// 不是就把解出来的块原样留下（有的资源没按 PKCS7 填充），而不是让整个包解密失败。
    /// </summary>
    public static byte[] DecryptText(byte[] script)
    {
        if (script.Length % BlockSize != 0)
            throw new InvalidDataException("TextAsset 长度不是 AES 块大小的整数倍，可能未加密或格式异常");

        using var aes = CreateAes();
        var plain = aes.DecryptCbc(script, aes.IV, PaddingMode.None);
        if (plain.Length == 0)
            return plain;

        int padding = plain[^1];
        if (padding is < 1 or > BlockSize)
            return plain;
        for (var i = plain.Length - padding; i < plain.Length; i++)
        {
            if (plain[i] != padding)
                return plain;
        }

        return plain[..^padding];
    }
}
