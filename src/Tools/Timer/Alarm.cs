using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows.Media;
using System.Windows.Threading;

namespace DynamicIsland;

enum AlarmTone { Default, Alternate, Soft, Silent }

sealed class Alarm
{
    SoundPlayer? _player;
    MediaPlayer? _risingPlayer;
    DispatcherTimer? _rise;

    public void Ring(AlarmTone tone = AlarmTone.Default, bool fadeIn = false)
    {
        Stop();
        if (tone == AlarmTone.Silent) return;
        try
        {
            string media = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
            string wav = Path.Combine(media, tone switch
            {
                AlarmTone.Alternate => "Alarm02.wav",
                AlarmTone.Soft => "Alarm03.wav",
                _ => "Alarm01.wav",
            });
            if (!File.Exists(wav)) wav = Path.Combine(media, "Alarm01.wav");
            if (!File.Exists(wav))
            {
                SystemSounds.Exclamation.Play();
                return;
            }
            if (fadeIn) PlayWithFade(wav);
            else PlayLoop(wav);
        }
        catch (Exception ex)
        {
            App.Log(ex);
        }
    }

    void PlayLoop(string wav)
    {
        _player = new SoundPlayer(wav);
        _player.PlayLooping();
    }

    void PlayWithFade(string wav)
    {
        const double startingVolume = 0.12, riseSeconds = 8;
        var player = new MediaPlayer { Volume = startingVolume };
        _risingPlayer = player;
        player.MediaOpened += (_, _) =>
        {
            if (_risingPlayer != player) return;
            long start = Stopwatch.GetTimestamp();
            var ramp = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _rise = ramp;
            ramp.Tick += (_, _) =>
            {
                double progress = Math.Min(1, Stopwatch.GetElapsedTime(start).TotalSeconds / riseSeconds);
                player.Volume = startingVolume + (1 - startingVolume) * progress;
                if (progress >= 1) ramp.Stop();
            };
            ramp.Start();
            player.Play();
        };
        player.MediaEnded += (_, _) =>
        {
            if (_risingPlayer != player) return;
            player.Position = TimeSpan.Zero;
            player.Play();
        };
        player.MediaFailed += (_, args) =>
        {
            if (_risingPlayer != player) return;
            App.Log(args.ErrorException);
            Stop();
            try { PlayLoop(wav); }
            catch (Exception ex) { App.Log(ex); }
        };
        player.Open(new Uri(wav));
    }

    public void Stop()
    {
        _rise?.Stop();
        _rise = null;
        var rising = _risingPlayer;
        _risingPlayer = null;
        try
        {
            rising?.Close();
            _player?.Stop();
            _player?.Dispose();
        }
        catch (Exception failure) { App.Log(failure); }
        _player = null;
    }
}
