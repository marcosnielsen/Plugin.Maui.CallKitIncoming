using AVFoundation;
using CallKit;
using Foundation;
using UIKit;
using UserNotifications;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>
/// Implementação iOS com CallKit. Port de SwiftFlutterCallkitIncomingPlugin.swift.
/// </summary>
public sealed partial class CallKitIncomingImplementation : CallKitIncomingBase
{
    const string VoipTokenKey = "Plugin.Maui.CallKitIncoming.VoipToken";
    const string MissedCategoryId = "plugin.maui.callkitincoming.missed";
    const string CallbackActionId = "plugin.maui.callkitincoming.callback";

    readonly CXCallController callController = new();
    readonly HashSet<string> answeredIds = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> outgoingIds = new(StringComparer.OrdinalIgnoreCase);
    CXProvider? provider;
    ProviderDelegate? providerDelegate;
    IosParams lastIosParams = new();

    internal static CallKitIncomingImplementation? Instance =>
        CallKitIncoming.Current as CallKitIncomingImplementation;

    // ------------------------------------------------------------------ API

    public override Task ShowIncomingCallAsync(CallKitParams call)
    {
        var tcs = new TaskCompletionSource();
        ReportIncomingCall(call, error =>
        {
            if (error is null) tcs.TrySetResult();
            else tcs.TrySetException(new NSErrorException(error));
        });
        return tcs.Task;
    }

    /// <summary>
    /// Reporta a chamada ao CallKit. Usado também pelo PushKit, que precisa reportar
    /// de forma síncrona antes de chamar o completion do push.
    /// </summary>
    internal void ReportIncomingCall(CallKitParams call, Action<NSError?>? completion = null)
    {
        if (!Guid.TryParse(call.Id, out _))
        {
            completion?.Invoke(new NSError(new NSString("Plugin.Maui.CallKitIncoming"), 1,
                NSDictionary.FromObjectAndKey(new NSString($"Id '{call.Id}' não é um UUID válido."), NSError.LocalizedDescriptionKey)));
            return;
        }

        EnsureProvider(call);

        var update = new CXCallUpdate
        {
            RemoteHandle = new CXHandle(GetHandleType(call.Ios.HandleType), call.Handle ?? call.NameCaller ?? string.Empty),
            LocalizedCallerName = call.NameCaller ?? string.Empty,
            HasVideo = call.Type == CallType.Video,
            SupportsDtmf = call.Ios.SupportsDtmf,
            SupportsHolding = call.Ios.SupportsHolding,
            SupportsGrouping = call.Ios.SupportsGrouping,
            SupportsUngrouping = call.Ios.SupportsUngrouping,
        };

        var uuid = new NSUuid(call.Id);
        provider!.ReportNewIncomingCall(uuid, update, error =>
        {
            if (error is null)
            {
                AddActiveCall(call);
                Raise(CallEventType.Incoming, call);
                ScheduleTimeout(call);
            }
            completion?.Invoke(error);
        });
    }

    public override Task ShowMissedCallNotificationAsync(CallKitParams call)
    {
        var settings = call.MissedCallNotification ?? new NotificationParams();
        if (!settings.ShowNotification)
            return Task.CompletedTask;

        RegisterMissedCallCategory(settings);

        var content = new UNMutableNotificationContent
        {
            Title = call.NameCaller ?? call.Handle ?? "Chamada",
            Body = settings.Subtitle ?? "Chamada perdida",
            Sound = UNNotificationSound.Default,
            CategoryIdentifier = settings.IsShowCallback ? MissedCategoryId : string.Empty,
            UserInfo = ToNSDictionary(call.ToDictionary()),
        };

        var request = UNNotificationRequest.FromIdentifier(call.Id, content, null);
        var tcs = new TaskCompletionSource();
        UNUserNotificationCenter.Current.AddNotificationRequest(request, _ => tcs.TrySetResult());
        return tcs.Task;
    }

    // No iOS o CallKit controla a tela; não há o que esconder sem encerrar a chamada.
    public override Task HideIncomingCallAsync(CallKitParams call) => Task.CompletedTask;

    public override Task StartCallAsync(CallKitParams call)
    {
        if (!Guid.TryParse(call.Id, out _))
            throw new ArgumentException($"No iOS o Id precisa ser um UUID. Recebido: '{call.Id}'.", nameof(call));

        EnsureProvider(call);
        AddActiveCall(call);
        outgoingIds.Add(call.Id);

        var handle = new CXHandle(GetHandleType(call.Ios.HandleType), call.Handle ?? call.NameCaller ?? string.Empty);
        var action = new CXStartCallAction(new NSUuid(call.Id), handle)
        {
            Video = call.Type == CallType.Video,
        };
        return RequestTransactionAsync(action);
    }

    public override Task SetCallConnectedAsync(string id)
    {
        var call = FindActiveCall(id);
        if (call is null || provider is null)
            return Task.CompletedTask;

        if (outgoingIds.Contains(id))
            provider.ReportConnectedOutgoingCall(new NSUuid(id), NSDate.Now);

        Raise(CallEventType.Connected, call);
        return Task.CompletedTask;
    }

    public override Task EndCallAsync(string id)
    {
        if (!Guid.TryParse(id, out _))
            return Task.CompletedTask;
        return RequestTransactionAsync(new CXEndCallAction(new NSUuid(id)));
    }

    public override async Task EndAllCallsAsync()
    {
        foreach (var call in GetActiveCalls())
            await EndCallAsync(call.Id);
    }

    public override Task MuteCallAsync(string id, bool isMuted = true)
    {
        if (!Guid.TryParse(id, out _))
            return Task.CompletedTask;
        return RequestTransactionAsync(new CXSetMutedCallAction(new NSUuid(id), isMuted));
    }

    public override Task HoldCallAsync(string id, bool isOnHold = true)
    {
        if (!Guid.TryParse(id, out _))
            return Task.CompletedTask;
        return RequestTransactionAsync(new CXSetHeldCallAction(new NSUuid(id), isOnHold));
    }

    public override string GetVoipPushToken() =>
        NSUserDefaults.StandardUserDefaults.StringForKey(VoipTokenKey) ?? string.Empty;

    internal void SetVoipPushToken(string token)
    {
        NSUserDefaults.StandardUserDefaults.SetString(token, VoipTokenKey);
        Raise(CallEventType.VoipTokenUpdated, null, new Dictionary<string, string> { ["voipToken"] = token });
    }

    public override async Task<bool> RequestNotificationPermissionAsync()
    {
        var (granted, _) = await UNUserNotificationCenter.Current.RequestAuthorizationAsync(
            UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound | UNAuthorizationOptions.Badge);
        return granted;
    }

    public override bool CanUseFullScreenIntent() => true;

    public override Task RequestFullScreenIntentPermissionAsync() => Task.CompletedTask;

    /// <summary>
    /// Chame a partir do seu UNUserNotificationCenterDelegate quando o usuário tocar
    /// na notificação de chamada perdida. Retorna true se a notificação era do plugin.
    /// </summary>
    public bool HandleNotificationResponse(UNNotificationResponse response)
    {
        var content = response.Notification.Request.Content;
        if (content.CategoryIdentifier != MissedCategoryId)
            return false;

        var data = new Dictionary<string, string>();
        foreach (var key in content.UserInfo.Keys)
            data[key.ToString()] = content.UserInfo[key]?.ToString() ?? string.Empty;

        var call = CallKitParams.FromDictionary(data);
        call.Extra.Remove("isAccepted");
        Raise(CallEventType.Callback, call);
        return true;
    }

    // ------------------------------------------------------------- internos

    void EnsureProvider(CallKitParams call)
    {
        lastIosParams = call.Ios;
        var configuration = CreateConfiguration(call);
        if (provider is null)
        {
            provider = new CXProvider(configuration);
            providerDelegate = new ProviderDelegate(this);
            provider.SetDelegate(providerDelegate, null);
        }
        else
        {
            provider.Configuration = configuration;
        }
    }

    static CXProviderConfiguration CreateConfiguration(CallKitParams call)
    {
        var configuration = new CXProviderConfiguration
        {
            SupportsVideo = call.Ios.SupportsVideo,
            MaximumCallGroups = (nuint)Math.Max(1, call.Ios.MaximumCallGroups),
            MaximumCallsPerCallGroup = (nuint)Math.Max(1, call.Ios.MaximumCallsPerCallGroup),
            IncludesCallsInRecents = call.Ios.IncludesCallsInRecents,
            SupportedHandleTypes = new NSSet<NSNumber>(
                NSNumber.FromNInt((nint)(long)CXHandleType.Generic),
                NSNumber.FromNInt((nint)(long)CXHandleType.PhoneNumber),
                NSNumber.FromNInt((nint)(long)CXHandleType.EmailAddress)),
        };

        if (!string.IsNullOrEmpty(call.Ios.IconName))
        {
            var image = UIImage.FromBundle(call.Ios.IconName);
            if (image is not null)
                configuration.IconTemplateImageData = image.AsPNG();
        }

        if (!string.IsNullOrEmpty(call.Ios.RingtonePath) && call.Ios.RingtonePath != "system_ringtone_default")
            configuration.RingtoneSound = call.Ios.RingtonePath;

        return configuration;
    }

    static CXHandleType GetHandleType(string? type) => type switch
    {
        "number" => CXHandleType.PhoneNumber,
        "email" => CXHandleType.EmailAddress,
        _ => CXHandleType.Generic,
    };

    Task RequestTransactionAsync(CXAction action)
    {
        var tcs = new TaskCompletionSource();
        callController.RequestTransaction(new CXTransaction(action), error =>
        {
            if (error is null) tcs.TrySetResult();
            else tcs.TrySetException(new NSErrorException(error));
        });
        return tcs.Task;
    }

    void ScheduleTimeout(CallKitParams call)
    {
        if (call.DurationMs <= 0)
            return;

        var id = call.Id;
        _ = Task.Delay(call.DurationMs).ContinueWith(_ =>
        {
            UIApplication.SharedApplication.InvokeOnMainThread(() =>
            {
                var current = FindActiveCall(id);
                if (current is null || answeredIds.Contains(id) || outgoingIds.Contains(id))
                    return;

                provider?.ReportCall(new NSUuid(id), NSDate.Now, CXCallEndedReason.Unanswered);
                RemoveActiveCall(id);
                Raise(CallEventType.Timeout, current);
                _ = ShowMissedCallNotificationAsync(current);
            });
        }, TaskScheduler.Default);
    }

    void RegisterMissedCallCategory(NotificationParams settings)
    {
        var callback = UNNotificationAction.FromIdentifier(
            CallbackActionId,
            settings.CallbackText ?? "Retornar",
            UNNotificationActionOptions.Foreground);
        var category = UNNotificationCategory.FromIdentifier(
            MissedCategoryId,
            new[] { callback },
            Array.Empty<string>(),
            UNNotificationCategoryOptions.CustomDismissAction);
        UNUserNotificationCenter.Current.SetNotificationCategories(new NSSet<UNNotificationCategory>(category));
    }

    void ConfigureAudioSession()
    {
        if (!lastIosParams.ConfigureAudioSession)
            return;

        var session = AVAudioSession.SharedInstance();
        session.SetCategory(
            AVAudioSessionCategory.PlayAndRecord,
            AVAudioSessionCategoryOptions.AllowBluetooth
                | AVAudioSessionCategoryOptions.AllowBluetoothA2DP
                | AVAudioSessionCategoryOptions.DuckOthers);
        session.SetMode(AVAudioSession.ModeVoiceChat, out _);
    }

    static NSDictionary ToNSDictionary(Dictionary<string, string> data)
    {
        var dict = new NSMutableDictionary();
        foreach (var (k, v) in data)
            dict[new NSString(k)] = new NSString(v);
        return dict;
    }

    // ---------------------------------------------------- CXProviderDelegate

    sealed class ProviderDelegate : CXProviderDelegate
    {
        readonly CallKitIncomingImplementation owner;

        public ProviderDelegate(CallKitIncomingImplementation owner) => this.owner = owner;

        public override void DidReset(CXProvider provider)
        {
            owner.ClearActiveCalls();
            owner.answeredIds.Clear();
            owner.outgoingIds.Clear();
            owner.Raise(CallEventType.ProviderReset);
        }

        public override void PerformStartCallAction(CXProvider provider, CXStartCallAction action)
        {
            var id = action.CallUuid.AsString();
            var call = owner.FindActiveCall(id);
            owner.ConfigureAudioSession();
            provider.ReportConnectingOutgoingCall(action.CallUuid, NSDate.Now);
            owner.Raise(CallEventType.Start, call);
            action.Fulfill();
        }

        public override void PerformAnswerCallAction(CXProvider provider, CXAnswerCallAction action)
        {
            var id = action.CallUuid.AsString();
            var call = owner.FindActiveCall(id);
            if (call is null)
            {
                action.Fail();
                return;
            }

            owner.answeredIds.Add(id);
            call.IsAccepted = true;
            owner.ConfigureAudioSession();
            owner.Raise(CallEventType.Accept, call);
            action.Fulfill();
        }

        public override void PerformEndCallAction(CXProvider provider, CXEndCallAction action)
        {
            var id = action.CallUuid.AsString();
            var call = owner.RemoveActiveCall(id);
            var wasAnswered = owner.answeredIds.Remove(id) | owner.outgoingIds.Remove(id);

            owner.Raise(wasAnswered ? CallEventType.Ended : CallEventType.Decline,
                call ?? new CallKitParams { Id = id });
            action.Fulfill();
        }

        public override void PerformSetHeldCallAction(CXProvider provider, CXSetHeldCallAction action)
        {
            var id = action.CallUuid.AsString();
            var call = owner.FindActiveCall(id);
            if (call is null)
            {
                action.Fail();
                return;
            }

            owner.Raise(CallEventType.ToggleHold, call,
                new Dictionary<string, string> { ["isOnHold"] = action.OnHold ? "true" : "false" });
            action.Fulfill();
        }

        public override void PerformSetMutedCallAction(CXProvider provider, CXSetMutedCallAction action)
        {
            var id = action.CallUuid.AsString();
            var call = owner.FindActiveCall(id);
            if (call is null)
            {
                action.Fail();
                return;
            }

            owner.Raise(CallEventType.ToggleMute, call,
                new Dictionary<string, string> { ["isMuted"] = action.Muted ? "true" : "false" });
            action.Fulfill();
        }

        public override void PerformPlayDtmfCallAction(CXProvider provider, CXPlayDtmfCallAction action)
        {
            var id = action.CallUuid.AsString();
            var call = owner.FindActiveCall(id);
            if (call is null)
            {
                action.Fail();
                return;
            }

            owner.Raise(CallEventType.ToggleDtmf, call,
                new Dictionary<string, string> { ["digits"] = action.Digits ?? string.Empty });
            action.Fulfill();
        }

        public override void TimedOutPerformingAction(CXProvider provider, CXAction action)
        {
            if (action is CXCallAction callAction)
            {
                var call = owner.FindActiveCall(callAction.CallUuid.AsString());
                owner.Raise(CallEventType.Timeout, call);
            }
        }

        public override void DidActivateAudioSession(CXProvider provider, AVAudioSession audioSession) =>
            owner.Raise(CallEventType.AudioSessionActivated);

        public override void DidDeactivateAudioSession(CXProvider provider, AVAudioSession audioSession) =>
            owner.Raise(CallEventType.AudioSessionDeactivated);
    }
}
