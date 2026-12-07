using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using Microsoft.Maui.ApplicationModel;
using AndroidSettings = Android.Provider.Settings;
using AndroidUri = Android.Net.Uri;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>
/// Implementação Android: notificação de chamada (CallStyle no Android 12+) com tela cheia,
/// toque em loop e vibração. Port de CallkitNotificationManager.kt + CallkitIncomingBroadcastReceiver.kt.
/// </summary>
public sealed partial class CallKitIncomingImplementation : CallKitIncomingBase
{
    readonly Handler mainHandler = new(Looper.MainLooper!);
    readonly Dictionary<string, Java.Lang.IRunnable> timeouts = new(StringComparer.OrdinalIgnoreCase);

    internal static CallKitIncomingImplementation? Instance =>
        CallKitIncoming.Current as CallKitIncomingImplementation;

    static Context Context => Android.App.Application.Context;

    static NotificationManager NotificationManager =>
        (NotificationManager)Context.GetSystemService(Context.NotificationService)!;

    // Hash estável (FNV-1a): string.GetHashCode() muda a cada processo, e o app pode ser
    // reiniciado entre mostrar a notificação e o usuário tocar em "Recusar".
    internal static int NotificationId(string callId)
    {
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var ch in callId)
                hash = (hash ^ ch) * 16777619;
            return hash & 0x7FFFFFF0;
        }
    }

    internal static int MissedNotificationId(string callId) => NotificationId(callId) + 1;

    // ------------------------------------------------------------------ API

    public override Task ShowIncomingCallAsync(CallKitParams call)
    {
        RunOnMain(() =>
        {
            CreateChannels(call.Android);
            AddActiveCall(call);

            var notification = CallNotificationBuilder.BuildIncoming(Context, call);
            NotificationManager.Notify(NotificationId(call.Id), notification);

            CallSoundPlayer.Start(Context, call.Android.RingtonePath);
            Raise(CallEventType.Incoming, call);
            ScheduleTimeout(call);

            // Com o app em primeiro plano o full-screen intent vira só um heads-up;
            // nesse caso abrimos a tela de chamada direto.
            if (call.Android.IsFullScreen && Platform.CurrentActivity is { } activity && !activity.IsFinishing)
            {
                var intent = CallKitIncomingActivity.CreateIntent(Context, call);
                activity.StartActivity(intent);
            }
        });
        return Task.CompletedTask;
    }

    public override Task ShowMissedCallNotificationAsync(CallKitParams call)
    {
        RunOnMain(() =>
        {
            var settings = call.MissedCallNotification ?? new NotificationParams();
            if (!settings.ShowNotification)
                return;

            CreateChannels(call.Android);
            var notification = CallNotificationBuilder.BuildMissed(Context, call, settings);
            NotificationManager.Notify(MissedNotificationId(call.Id), notification);
        });
        return Task.CompletedTask;
    }

    public override Task HideIncomingCallAsync(CallKitParams call)
    {
        RunOnMain(() => DismissIncoming(call.Id));
        return Task.CompletedTask;
    }

    public override Task StartCallAsync(CallKitParams call)
    {
        // v0.1: no Android não há tela de chamada de saída; só registra e avisa.
        AddActiveCall(call);
        Raise(CallEventType.Start, call);
        return Task.CompletedTask;
    }

    public override Task SetCallConnectedAsync(string id)
    {
        var call = FindActiveCall(id);
        if (call is not null)
        {
            RunOnMain(() => DismissIncoming(id));
            Raise(CallEventType.Connected, call);
        }
        return Task.CompletedTask;
    }

    public override Task EndCallAsync(string id)
    {
        RunOnMain(() =>
        {
            DismissIncoming(id);
            var call = RemoveActiveCall(id);
            if (call is not null)
                Raise(CallEventType.Ended, call);
        });
        return Task.CompletedTask;
    }

    public override Task EndAllCallsAsync()
    {
        foreach (var call in GetActiveCalls())
            _ = EndCallAsync(call.Id);
        return Task.CompletedTask;
    }

    public override Task MuteCallAsync(string id, bool isMuted = true)
    {
        var call = FindActiveCall(id);
        if (call is not null)
            Raise(CallEventType.ToggleMute, call, new Dictionary<string, string> { ["isMuted"] = isMuted ? "true" : "false" });
        return Task.CompletedTask;
    }

    public override Task HoldCallAsync(string id, bool isOnHold = true)
    {
        var call = FindActiveCall(id);
        if (call is not null)
            Raise(CallEventType.ToggleHold, call, new Dictionary<string, string> { ["isOnHold"] = isOnHold ? "true" : "false" });
        return Task.CompletedTask;
    }

    public override string GetVoipPushToken() => string.Empty;

    public override async Task<bool> RequestNotificationPermissionAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return NotificationManagerCompat.From(Context).AreNotificationsEnabled();

        var status = await Permissions.RequestAsync<Permissions.PostNotifications>();
        return status == PermissionStatus.Granted;
    }

    public override bool CanUseFullScreenIntent()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(34))
            return true;
        return NotificationManager.CanUseFullScreenIntent();
    }

    public override Task RequestFullScreenIntentPermissionAsync()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(34) && !NotificationManager.CanUseFullScreenIntent())
        {
            var intent = new Intent(AndroidSettings.ActionManageAppUseFullScreenIntent,
                AndroidUri.Parse("package:" + Context.PackageName));
            intent.AddFlags(ActivityFlags.NewTask);
            Context.StartActivity(intent);
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Chame no OnCreate/OnNewIntent da MainActivity. Se o app foi aberto pelo botão
    /// "Atender", devolve a chamada aceita (o evento Accept também já foi disparado).
    /// </summary>
    public static CallKitParams? GetAcceptedCall(Intent? intent)
    {
        var bundle = intent?.GetBundleExtra(CallKitConstants.ExtraAcceptedCall);
        return bundle is null ? null : BundleConverter.ToParams(bundle);
    }

    // ------------------------------------------------- chamados pelos componentes

    internal void OnAccepted(CallKitParams call)
    {
        DismissIncoming(call.Id);
        var active = FindActiveCall(call.Id) ?? call;
        active.IsAccepted = true;
        AddActiveCall(active);
        Raise(CallEventType.Accept, active);
    }

    internal void OnDeclined(CallKitParams call)
    {
        DismissIncoming(call.Id);
        var active = RemoveActiveCall(call.Id) ?? call;
        Raise(CallEventType.Decline, active);
    }

    internal void OnTimeout(string id, CallKitParams? fromIntent = null)
    {
        // Sem a chamada em memória (processo reiniciado), usa os dados que vieram no Intent.
        var call = FindActiveCall(id) ?? fromIntent;
        if (call is null || call.IsAccepted)
            return;

        DismissIncoming(id);
        RemoveActiveCall(id);
        Raise(CallEventType.Timeout, call);
        _ = ShowMissedCallNotificationAsync(call);
    }

    internal void OnCallback(CallKitParams call)
    {
        NotificationManager.Cancel(MissedNotificationId(call.Id));
        Raise(CallEventType.Callback, call);
    }

    // ------------------------------------------------------------- internos

    void DismissIncoming(string id)
    {
        CancelTimeout(id);
        CallSoundPlayer.Stop();
        NotificationManager.Cancel(NotificationId(id));
        CallKitIncomingActivity.FinishIfShowing(id);
    }

    void ScheduleTimeout(CallKitParams call)
    {
        CancelTimeout(call.Id);
        if (call.DurationMs <= 0)
            return;

        var id = call.Id;
        var runnable = new Java.Lang.Runnable(() => OnTimeout(id));
        timeouts[id] = runnable;
        mainHandler.PostDelayed(runnable, call.DurationMs);
    }

    void CancelTimeout(string id)
    {
        if (timeouts.Remove(id, out var runnable))
            mainHandler.RemoveCallbacks(runnable);
    }

    void RunOnMain(Action action)
    {
        if (Looper.MyLooper() == Looper.MainLooper)
            action();
        else
            mainHandler.Post(action);
    }

    static void CreateChannels(AndroidParams android)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return;

        var incoming = new NotificationChannel(
            CallKitConstants.ChannelIncoming,
            android.IncomingCallNotificationChannelName,
            NotificationImportance.High)
        {
            LockscreenVisibility = NotificationVisibility.Public,
        };
        // O toque é tocado pelo CallSoundPlayer, em loop; o canal fica sem som.
        incoming.SetSound(null, null);
        incoming.EnableVibration(false);

        var missed = new NotificationChannel(
            CallKitConstants.ChannelMissed,
            android.MissedCallNotificationChannelName,
            NotificationImportance.Default);

        NotificationManager.CreateNotificationChannel(incoming);
        NotificationManager.CreateNotificationChannel(missed);
    }
}
