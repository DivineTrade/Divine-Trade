// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Media;
using System.Windows.Media;
using System.Windows.Threading;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Local user-selected MP3/WAV, with the original bundled sound as fallback.
// No downloads, network streams, game-file extraction or dependency on PoE.
// Playback is optional and a missing/invalid sound never stops an inspection.
internal sealed class HighlightFeedbackAudio : IDisposable
{
    internal string? Category { get; set; }
    private readonly System.Collections.Generic.Dictionary<string,SoundPlayer> _effects=new();
    private SoundPlayer? _player;
    private MemoryStream? _buffer;
    private MediaPlayer? _custom;
    private bool _customReady, _pendingPlay;
    private readonly DispatcherTimer _openTimeout = new() { Interval=TimeSpan.FromMilliseconds(1200) };

    public HighlightFeedbackAudio() => _openTimeout.Tick+=(_,_)=>DropCustom(playPendingFallback:true);

    public static bool IsSupportedLocalFile(string? path)
    {
        if(string.IsNullOrWhiteSpace(path) || path.Length>1024 || !Path.IsPathFullyQualified(path))return false;
        try
        {
            string full=Path.GetFullPath(path);
            if(!Uri.TryCreate(full,UriKind.Absolute,out var uri) || !uri.IsFile || uri.IsUnc)return false;
            string? root=Path.GetPathRoot(full);
            if(root is null || new DriveInfo(root).DriveType is DriveType.Network or DriveType.NoRootDirectory)return false;
            if(Path.GetExtension(full).ToLowerInvariant() is not (".wav" or ".mp3"))return false;
            var file=new FileInfo(full);
            return file.Exists && file.Length>0 && file.Length<=4*1024*1024;
        }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        { return false; }
    }

    public void Configure(bool enabled,int percent,string? customPath=null)
    {
        Dispose();
        if(!enabled || percent<=0)return;
        // Preload the original sound even when a custom file is configured.
        // If a file goes missing or Windows can't decode it, this still works.
        try
        {
            using var source=typeof(HighlightFeedbackAudio).Assembly.GetManifestResourceStream("DivineTrade.Windows.HighlightTink");
            if(source is not null)
            {
                using var data=new MemoryStream();
                source.CopyTo(data);
                _buffer=new MemoryStream(HighlightSoundWave.WithVolume(data.ToArray(),percent),writable:false);
                _player=new SoundPlayer(_buffer);
                _player.Load();
            }
        }
        catch(Exception ex) when(Recoverable(ex))
        { _player?.Dispose();_player=null;_buffer?.Dispose();_buffer=null; }
        foreach(var name in new[]{"Forge","Juice","Crowned","Cadiro"})
        {
            try
            {
                using var sound=typeof(HighlightFeedbackAudio).Assembly.GetManifestResourceStream("DivineTrade.Windows."+name);
                if(sound==null)continue;
                using var data=new MemoryStream();
                sound.CopyTo(data);
                var effect=new SoundPlayer(new MemoryStream(HighlightSoundWave.WithVolume(data.ToArray(),percent),false));
                effect.Load();
                _effects.Add(name.ToLowerInvariant(),effect);
            }
            catch(Exception ex) when(Recoverable(ex)) { }
        }
        if(!IsSupportedLocalFile(customPath))return;
        try
        {
            var player=new MediaPlayer {Volume=Math.Clamp(percent,0,100)/100d};
            _custom=player;
            player.MediaOpened+=(_,_) =>
            {
                if(!ReferenceEquals(_custom,player))return;
                // Keep this an alert, not an arbitrary lengthy audio track.
                if(!player.NaturalDuration.HasTimeSpan || player.NaturalDuration.TimeSpan<=TimeSpan.Zero ||
                    player.NaturalDuration.TimeSpan>TimeSpan.FromSeconds(6))
                { DropCustom(playPendingFallback:true);return; }
                _customReady=true;_openTimeout.Stop();
                if(_pendingPlay)Play();
            };
            player.MediaFailed+=(_,_)=> {if(ReferenceEquals(_custom,player))DropCustom(playPendingFallback:true);};
            player.Open(new Uri(Path.GetFullPath(customPath!),UriKind.Absolute));
        }
        catch(Exception ex) when(Recoverable(ex))
        { DropCustom(playPendingFallback:true); }
    }

    public bool IsReady => _player is not null || _custom is not null;
    public void Play()
    {
        if(_custom is { } player)
        {
            if(!_customReady)
            {
                // A custom preview may be requested immediately after Open.
                // Play once on MediaOpened or use the fallback on a deadline.
                _pendingPlay=true;_openTimeout.Stop();_openTimeout.Start();return;
            }
            _pendingPlay=false;_openTimeout.Stop();
            try { player.Position=TimeSpan.Zero;player.Play();return; }
            catch(Exception ex) when(Recoverable(ex)) { DropCustom(); }
        }
        PlayBundled();
    }

    private void PlayBundled()
    {
        if(Category is {} id && HighlightCategories.Find(id) is {} def && _effects.TryGetValue(def.Motion,out var effect))
        {
            try { effect.Play();return; }
            catch(Exception ex) when(Recoverable(ex)) { }
        }
        try { _player?.Play(); }
        catch(Exception ex) when(Recoverable(ex))
        { _player?.Dispose();_player=null;_buffer?.Dispose();_buffer=null; }
    }

    private void DropCustom(bool playPendingFallback=false)
    {
        bool play=playPendingFallback&&_pendingPlay;
        _pendingPlay=false;_customReady=false;_openTimeout.Stop();
        var player=_custom;_custom=null;
        try { player?.Close(); }
        catch(Exception ex) when(Recoverable(ex)) { }
        if(play)PlayBundled();
    }

    public void Stop()
    {
        _pendingPlay=false;_openTimeout.Stop();
        try { if(_customReady)_custom?.Stop(); }
        catch(Exception ex) when(Recoverable(ex)) { DropCustom(); }
        try { _player?.Stop(); }
        catch(Exception ex) when(Recoverable(ex)) { }
    }

    // Dismissed previews must not produce a delayed sound after an async open.
    // Already-started short alerts may finish, as with the previous sound.
    public void CancelPending() { _pendingPlay=false;_openTimeout.Stop(); }

    public void Dispose()
    {
        Stop();DropCustom();
        foreach(var effect in _effects.Values){effect.Stream?.Dispose();effect.Dispose();}
        _effects.Clear();
        _player?.Dispose();_player=null;_buffer?.Dispose();_buffer=null;
    }

    private static bool Recoverable(Exception ex)=>ex is IOException or InvalidDataException or InvalidOperationException or
        ArgumentException or TimeoutException or System.ComponentModel.Win32Exception or
        NotSupportedException or System.Security.SecurityException or UnauthorizedAccessException;
}
