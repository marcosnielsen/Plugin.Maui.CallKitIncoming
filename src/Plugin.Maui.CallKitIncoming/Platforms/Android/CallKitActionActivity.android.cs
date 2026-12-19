using Android.App;
using Android.Content;
using Android.OS;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>
/// Activity invisível para "Atender" e "Retornar". O Android 12+ proíbe abrir uma tela a
/// partir de um BroadcastReceiver disparado por notificação (trampoline), então essas ações
/// apontam direto para esta Activity, que avisa o plugin, abre o app e se fecha.
/// Equivale ao TransparentActivity.kt.
/// </summary>
[Activity(
    Name = "plugin.maui.callkitincoming.CallKitActionActivity",
    Theme = "@android:style/Theme.Translucent.NoTitleBar",
    Exported = false,
    ExcludeFromRecents = true,
    NoHistory = true,
    TaskAffinity = "",
    LaunchMode = Android.Content.PM.LaunchMode.SingleInstance)]
public sealed class CallKitActionActivity : Activity
{
    internal static Intent CreateIntent(Context context, string action, CallKitParams call)
    {
        var intent = new Intent(context, typeof(CallKitActionActivity));
        intent.SetAction(action);
        intent.PutExtra(CallKitConstants.ExtraCallData, BundleConverter.ToBundle(call));
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.NoAnimation);
        return intent;
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Handle(Intent);
        Finish();
        OverridePendingTransition(0, 0);
    }

    void Handle(Intent? intent)
    {
        var bundle = intent?.GetBundleExtra(CallKitConstants.ExtraCallData);
        if (bundle is null)
            return;

        var call = BundleConverter.ToParams(bundle);
        var impl = CallKitIncomingImplementation.Instance;

        switch (intent!.Action)
        {
            case CallKitConstants.ActionAccept:
                call.IsAccepted = true;
                impl?.OnAccepted(call);
                OpenApp(call, accepted: true);
                break;

            case CallKitConstants.ActionCallback:
                impl?.OnCallback(call);
                OpenApp(call, accepted: false);
                break;
        }
    }

    void OpenApp(CallKitParams call, bool accepted)
    {
        var launch = PackageManager?.GetLaunchIntentForPackage(PackageName!);
        if (launch is null)
            return;

        launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ReorderToFront);
        if (accepted)
            launch.PutExtra(CallKitConstants.ExtraAcceptedCall, BundleConverter.ToBundle(call));

        if (OperatingSystem.IsAndroidVersionAtLeast(27))
        {
            var keyguard = (KeyguardManager?)GetSystemService(KeyguardService);
            keyguard?.RequestDismissKeyguard(this, null);
        }

        StartActivity(launch);
    }
}
