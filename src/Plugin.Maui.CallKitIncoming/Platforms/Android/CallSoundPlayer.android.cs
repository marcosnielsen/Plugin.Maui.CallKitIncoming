using Android.Content;
using Android.Media;
using Android.OS;
using AndroidUri = Android.Net.Uri;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>Toque em loop + vibração, respeitando o modo silencioso/vibrar do aparelho.</summary>
static class CallSoundPlayer
{
    static readonly long[] VibrationPattern = { 0, 1000, 1000 };
    static MediaPlayer? player;
    static Vibrator? vibrator;

    public static void Start(Context context, string? ringtoneName)
    {
        Stop();

        var audio = (AudioManager?)context.GetSystemService(Context.AudioService);
        var mode = audio?.RingerMode ?? RingerMode.Normal;

        if (mode != RingerMode.Silent)
            StartVibration(context);

        if (mode == RingerMode.Normal)
            StartRingtone(context, ringtoneName);
    }

    public static void Stop()
    {
        try
        {
            player?.Stop();
        }
        catch (Java.Lang.IllegalStateException)
        {
        }
        player?.Release();
        player = null;

        vibrator?.Cancel();
        vibrator = null;
    }

    static void StartRingtone(Context context, string? ringtoneName)
    {
        try
        {
            var uri = ResolveRingtone(context, ringtoneName);
            if (uri is null)
                return;

            player = new MediaPlayer();
            player.SetAudioAttributes(new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.NotificationRingtone)!
                .SetContentType(AudioContentType.Sonification)!
                .Build()!);
            player.SetDataSource(context, uri);
            player.Looping = true;
            player.Prepare();
            player.Start();
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("CallKitIncoming", $"Não foi possível tocar o toque: {ex.Message}");
            player?.Release();
            player = null;
        }
    }

    static AndroidUri? ResolveRingtone(Context context, string? name)
    {
        if (!string.IsNullOrWhiteSpace(name) && name != "system_ringtone_default")
        {
            var resName = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            var resId = context.Resources?.GetIdentifier(resName, "raw", context.PackageName) ?? 0;
            if (resId != 0)
                return AndroidUri.Parse($"android.resource://{context.PackageName}/{resId}");
        }
        return RingtoneManager.GetActualDefaultRingtoneUri(context, RingtoneType.Ringtone)
            ?? RingtoneManager.GetDefaultUri(RingtoneType.Ringtone);
    }

    static void StartVibration(Context context)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            var manager = (VibratorManager?)context.GetSystemService(Context.VibratorManagerService);
            vibrator = manager?.DefaultVibrator;
        }
        else
        {
#pragma warning disable CA1422 // API antiga, usada só abaixo do Android 12
            vibrator = (Vibrator?)context.GetSystemService(Context.VibratorService);
#pragma warning restore CA1422
        }

        if (vibrator is null || !vibrator.HasVibrator)
            return;

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            vibrator.Vibrate(VibrationEffect.CreateWaveform(VibrationPattern, 0));
    }
}
