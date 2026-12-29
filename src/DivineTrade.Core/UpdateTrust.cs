// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public static class UpdateTrust
{
    public static void Verify(string key, byte[] payload, byte[] signature)
    {
        using var signer=ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key),out _);
        if (!signer.VerifyData(payload,signature,HashAlgorithmName.SHA256))
            throw new InvalidDataException("Invalid update signature.");
    }

    public static void CheckMetadata(string id,string file,string hash,long size)
    {
        if (id!="DivineTrade" || !Regex.IsMatch(file,@"\ADivineTrade-[0-9]+\.[0-9]+\.[0-9]+(-win)?-full\.nupkg\z") ||
            !Regex.IsMatch(hash,@"\A[0-9A-Fa-f]{64}\z") || size is <=0 or >536870912)
            throw new InvalidDataException("Invalid app update metadata.");
    }

    public static void VerifyPackage(Stream file,string hash,long size)
    {
        if(file.Length!=size || !Convert.ToHexString(SHA256.HashData(file)).Equals(hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid update package.");
    }
}
