using Android.App;
using Android.Content;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>Recebe "Recusar" e o timeout/descarte da notificação (ações que não abrem tela).</summary>
[BroadcastReceiver(Name = "plugin.maui.callkitincoming.CallKitActionReceiver", Enabled = true, Exported = false)]
public sealed class CallKitActionReceiver : BroadcastReceiver
{
    internal static Intent CreateIntent(Context context, string action, CallKitParams call)
    {
        var intent = new Intent(context, typeof(CallKitActionReceiver));
        intent.SetAction(action);
        intent.PutExtra(CallKitConstants.ExtraCallData, BundleConverter.ToBundle(call));
        return intent;
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        var bundle = intent?.GetBundleExtra(CallKitConstants.ExtraCallData);
        var impl = CallKitIncomingImplementation.Instance;
        if (bundle is null || impl is null)
            return;

        var call = BundleConverter.ToParams(bundle);
        switch (intent!.Action)
        {
            case CallKitConstants.ActionDecline:
                impl.OnDeclined(call);
                break;
            case CallKitConstants.ActionTimeout:
                impl.OnTimeout(call.Id, call);
                break;
        }
    }
}
