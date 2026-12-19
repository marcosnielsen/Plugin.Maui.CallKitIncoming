using Android.App;
using Android.Content;
using Android.Graphics;
using AndroidX.Core.App;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>Monta as notificações de chamada recebida e de chamada perdida.</summary>
static class CallNotificationBuilder
{
    const PendingIntentFlags Flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;

    public static Notification BuildIncoming(Context context, CallKitParams call)
    {
        var id = CallKitIncomingImplementation.NotificationId(call.Id);
        var a = call.Android;

        var fullScreen = PendingIntent.GetActivity(context, id,
            CallKitIncomingActivity.CreateIntent(context, call), Flags)!;
        var accept = PendingIntent.GetActivity(context, id + 1,
            CallKitActionActivity.CreateIntent(context, CallKitConstants.ActionAccept, call), Flags)!;
        var decline = PendingIntent.GetBroadcast(context, id + 2,
            CallKitActionReceiver.CreateIntent(context, CallKitConstants.ActionDecline, call), Flags)!;
        var timeout = PendingIntent.GetBroadcast(context, id + 3,
            CallKitActionReceiver.CreateIntent(context, CallKitConstants.ActionTimeout, call), Flags)!;

        var builder = new NotificationCompat.Builder(context, CallKitConstants.ChannelIncoming)
            .SetSmallIcon(SmallIcon(context))
            .SetCategory(NotificationCompat.CategoryCall)
            .SetPriority(NotificationCompat.PriorityMax)
            .SetVisibility(NotificationCompat.VisibilityPublic)
            .SetOngoing(true)
            .SetAutoCancel(false)
            .SetOnlyAlertOnce(true)
            .SetWhen(Java.Lang.JavaSystem.CurrentTimeMillis())
            .SetContentIntent(fullScreen)
            .SetDeleteIntent(timeout)!;

        if (a.IsFullScreen)
            builder.SetFullScreenIntent(fullScreen, true);

        if (call.DurationMs > 0)
            builder.SetTimeoutAfter(call.DurationMs);

        if (TryParseColor(a.ActionColor, out var color))
            builder.SetColor(color.ToArgb());

        var caller = call.NameCaller ?? call.Handle ?? string.Empty;

        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            // Android 12+: estilo nativo de chamada (botões verde/vermelho do sistema).
            var person = new Person.Builder()
                .SetName(caller)!
                .SetImportant(a.IsImportant)!
                .SetBot(a.IsBot)!
                .Build();

            builder.SetStyle(NotificationCompat.CallStyle
                .ForIncomingCall(person, decline, accept)
                .SetIsVideo(call.Type == CallType.Video));

            if (a.IsShowCallId && !string.IsNullOrEmpty(call.Handle))
                builder.SetContentText(call.Handle);
        }
        else
        {
            builder.SetContentTitle(caller);
            if (a.IsShowCallId && !string.IsNullOrEmpty(call.Handle))
                builder.SetContentText(call.Handle);

            builder.AddAction(0, a.TextDecline, decline);
            builder.AddAction(0, a.TextAccept, accept);
        }

        return builder.Build()!;
    }

    public static Notification BuildMissed(Context context, CallKitParams call, NotificationParams settings)
    {
        var id = CallKitIncomingImplementation.MissedNotificationId(call.Id);

        var builder = new NotificationCompat.Builder(context, CallKitConstants.ChannelMissed)
            .SetSmallIcon(SmallIcon(context))
            .SetContentTitle(call.NameCaller ?? call.Handle ?? "Chamada")
            .SetContentText(settings.Subtitle ?? "Chamada perdida")
            .SetCategory(NotificationCompat.CategoryMissedCall)
            .SetPriority(NotificationCompat.PriorityDefault)
            .SetAutoCancel(true)!;

        var openApp = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        if (openApp is not null)
            builder.SetContentIntent(PendingIntent.GetActivity(context, id, openApp, Flags));

        if (settings.IsShowCallback)
        {
            var callback = PendingIntent.GetActivity(context, id + 1,
                CallKitActionActivity.CreateIntent(context, CallKitConstants.ActionCallback, call), Flags)!;
            builder.AddAction(0, settings.CallbackText ?? "Retornar", callback);
        }

        if (TryParseColor(call.Android.ActionColor, out var color))
            builder.SetColor(color.ToArgb());

        return builder.Build()!;
    }

    static int SmallIcon(Context context)
    {
        var icon = context.ApplicationInfo?.Icon ?? 0;
        return icon != 0 ? icon : Android.Resource.Drawable.SymCallIncoming;
    }

    internal static bool TryParseColor(string? value, out Color color)
    {
        color = Color.Transparent;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        try
        {
            color = Color.ParseColor(value);
            return true;
        }
        catch (Java.Lang.IllegalArgumentException)
        {
            return false;
        }
    }
}
