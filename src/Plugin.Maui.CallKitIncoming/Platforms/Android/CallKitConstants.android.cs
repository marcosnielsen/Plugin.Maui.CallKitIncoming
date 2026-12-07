using Android;
using Android.App;

[assembly: UsesPermission(Manifest.Permission.PostNotifications)]
[assembly: UsesPermission(Manifest.Permission.UseFullScreenIntent)]
[assembly: UsesPermission(Manifest.Permission.Vibrate)]
[assembly: UsesPermission(Manifest.Permission.WakeLock)]
[assembly: UsesPermission(Manifest.Permission.DisableKeyguard)]
[assembly: UsesPermission(Manifest.Permission.TurnScreenOn)]

namespace Plugin.Maui.CallKitIncoming;

static class CallKitConstants
{
    public const string Prefix = "plugin.maui.callkitincoming.";

    public const string ActionAccept = Prefix + "ACTION_CALL_ACCEPT";
    public const string ActionDecline = Prefix + "ACTION_CALL_DECLINE";
    public const string ActionTimeout = Prefix + "ACTION_CALL_TIMEOUT";
    public const string ActionCallback = Prefix + "ACTION_CALL_CALLBACK";
    public const string ActionDismissMissed = Prefix + "ACTION_DISMISS_MISSED";

    public const string ExtraCallData = Prefix + "EXTRA_CALL_DATA";
    public const string ExtraAcceptedCall = Prefix + "EXTRA_ACCEPTED_CALL";

    public const string ChannelIncoming = "callkit_incoming_channel_v1";
    public const string ChannelMissed = "callkit_missed_channel_v1";
}
