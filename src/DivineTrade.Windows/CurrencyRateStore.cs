// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DivineTrade.Core;

namespace DivineTrade.Windows;

internal static class CurrencyRateStore
{
    private static string PathFor(string league)=>Path.Combine(InspectorSettings.RuntimePath,"currency-rates",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(league)))+".json");

    internal static CurrencyRateSnapshot? Load(string league)
    {
        try { var file=PathFor(league); return File.Exists(file)?CurrencyRateSnapshot.Parse(Read(file),league,DateTimeOffset.UtcNow):null; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException) { return null; }
    }
    internal static string Read(string path)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length>64_000)throw new InvalidDataException("Currency snapshot too large.");
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd();
    }
    internal static void Save(string league,string json)
    {
        CurrencyRateSnapshot.Parse(json,league,DateTimeOffset.UtcNow);
        string file=PathFor(league);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=file+".tmp";
        File.WriteAllText(temp,json);
        File.Move(temp,file,true);
    }
    internal static void Clear(string league){ var file=PathFor(league); if(File.Exists(file))File.Delete(file); }
}
