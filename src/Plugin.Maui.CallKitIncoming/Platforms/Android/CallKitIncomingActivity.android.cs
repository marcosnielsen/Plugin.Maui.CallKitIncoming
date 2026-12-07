using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>
/// Tela cheia de chamada recebida (aparece por cima da tela bloqueada).
/// Versão enxuta do CallkitIncomingActivity.kt, com layout montado em código para
/// não depender de recursos XML.
/// </summary>
[Activity(
    Name = "plugin.maui.callkitincoming.CallKitIncomingActivity",
    Theme = "@android:style/Theme.Material.NoActionBar.Fullscreen",
    Exported = false,
    ExcludeFromRecents = true,
    TaskAffinity = "",
    LaunchMode = Android.Content.PM.LaunchMode.SingleInstance,
    ScreenOrientation = Android.Content.PM.ScreenOrientation.Portrait)]
public sealed class CallKitIncomingActivity : Activity
{
    static WeakReference<CallKitIncomingActivity>? current;

    CallKitParams? call;

    internal static Intent CreateIntent(Context context, CallKitParams call)
    {
        var intent = new Intent(context, typeof(CallKitIncomingActivity));
        intent.PutExtra(CallKitConstants.ExtraCallData, BundleConverter.ToBundle(call));
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.NoUserAction);
        return intent;
    }

    internal static void FinishIfShowing(string callId)
    {
        if (current is not null && current.TryGetTarget(out var activity)
            && !activity.IsFinishing
            && string.Equals(activity.call?.Id, callId, StringComparison.OrdinalIgnoreCase))
        {
            activity.FinishAndRemoveTask();
        }
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        ShowOverLockScreen();
        Bind(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Bind(intent);
    }

    protected override void OnDestroy()
    {
        if (current is not null && current.TryGetTarget(out var a) && a == this)
            current = null;
        base.OnDestroy();
    }

#pragma warning disable CA1422, CS0618 // Flags antigas usadas só abaixo do Android 8.1
    void ShowOverLockScreen()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(27))
        {
            SetShowWhenLocked(true);
            SetTurnScreenOn(true);
        }
        else
        {
            Window?.AddFlags(WindowManagerFlags.ShowWhenLocked
                | WindowManagerFlags.TurnScreenOn
                | WindowManagerFlags.DismissKeyguard);
        }
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
    }
#pragma warning restore CA1422, CS0618

    void Bind(Intent? intent)
    {
        var bundle = intent?.GetBundleExtra(CallKitConstants.ExtraCallData);
        if (bundle is null)
        {
            Finish();
            return;
        }

        call = BundleConverter.ToParams(bundle);

        // A chamada pode ter terminado enquanto a tela abria. Confere pela notificação,
        // que sobrevive mesmo se o processo do app foi reiniciado.
        var manager = (NotificationManager?)GetSystemService(NotificationService);
        var notificationId = CallKitIncomingImplementation.NotificationId(call.Id);
        if (manager is not null && manager.GetActiveNotifications()?.Any(n => n.Id == notificationId) == false)
        {
            Finish();
            return;
        }

        current = new WeakReference<CallKitIncomingActivity>(this);
        SetContentView(BuildLayout(call));
    }

    View BuildLayout(CallKitParams c)
    {
        var a = c.Android;
        CallNotificationBuilder.TryParseColor(a.BackgroundColor, out var bg);
        if (!CallNotificationBuilder.TryParseColor(a.TextColor, out var fg))
            fg = Color.White;

        var root = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
        };
        root.SetGravity(GravityFlags.CenterHorizontal);
        root.SetBackgroundColor(bg == Color.Transparent ? Color.ParseColor("#0955fa") : bg);
        root.SetPadding(Dp(24), Dp(96), Dp(24), Dp(64));

        var appName = new TextView(this) { Text = c.AppName ?? string.Empty };
        appName.SetTextColor(fg);
        appName.SetTextSize(ComplexUnitType.Sp, 16);
        appName.Alpha = 0.8f;
        appName.Gravity = GravityFlags.Center;
        root.AddView(appName);

        var name = new TextView(this) { Text = c.NameCaller ?? c.Handle ?? string.Empty };
        name.SetTextColor(fg);
        name.SetTextSize(ComplexUnitType.Sp, 32);
        name.Gravity = GravityFlags.Center;
        name.SetPadding(0, Dp(24), 0, Dp(8));
        root.AddView(name);

        if (a.IsShowCallId && !string.IsNullOrEmpty(c.Handle))
        {
            var handle = new TextView(this) { Text = c.Handle };
            handle.SetTextColor(fg);
            handle.SetTextSize(ComplexUnitType.Sp, 18);
            handle.Alpha = 0.8f;
            handle.Gravity = GravityFlags.Center;
            root.AddView(handle);
        }

        var type = new TextView(this) { Text = c.Type == CallType.Video ? "Chamada de vídeo" : "Chamada de voz" };
        type.SetTextColor(fg);
        type.SetTextSize(ComplexUnitType.Sp, 14);
        type.Alpha = 0.7f;
        type.Gravity = GravityFlags.Center;
        type.SetPadding(0, Dp(8), 0, 0);
        root.AddView(type);

        root.AddView(new Space(this), new LinearLayout.LayoutParams(1, 0, 1f));

        var buttons = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        buttons.SetGravity(GravityFlags.Center);
        buttons.AddView(RoundButton(a.TextDecline, Color.ParseColor("#E53935"), fg,
                Android.Resource.Drawable.IcMenuCloseClearCancel, OnDeclineClicked),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        buttons.AddView(RoundButton(a.TextAccept, Color.ParseColor("#43A047"), fg,
                Android.Resource.Drawable.SymActionCall, OnAcceptClicked),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        root.AddView(buttons);

        return root;
    }

    View RoundButton(string label, Color color, Color textColor, int icon, Action onClick)
    {
        var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        column.SetGravity(GravityFlags.CenterHorizontal);

        var circle = new GradientDrawable();
        circle.SetShape(ShapeType.Oval);
        circle.SetColor(color);

        var button = new ImageButton(this)
        {
            Background = circle,
            ContentDescription = label,
        };
        button.SetImageResource(icon);
        button.SetColorFilter(Color.White);
        button.Click += (_, _) => onClick();
        column.AddView(button, new LinearLayout.LayoutParams(Dp(72), Dp(72)));

        var text = new TextView(this) { Text = label };
        text.SetTextColor(textColor);
        text.SetTextSize(ComplexUnitType.Sp, 14);
        text.Gravity = GravityFlags.Center;
        text.SetPadding(0, Dp(8), 0, 0);
        column.AddView(text);

        return column;
    }

    void OnAcceptClicked()
    {
        if (call is null)
            return;
        StartActivity(CallKitActionActivity.CreateIntent(this, CallKitConstants.ActionAccept, call));
        FinishAndRemoveTask();
    }

    void OnDeclineClicked()
    {
        if (call is not null)
            CallKitIncomingImplementation.Instance?.OnDeclined(call);
        FinishAndRemoveTask();
    }

    public override void OnBackPressed()
    {
        // Voltar não recusa a chamada: só tira a tela da frente (a notificação continua).
        MoveTaskToBack(true);
    }

    int Dp(int value) =>
        (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, value, Resources!.DisplayMetrics);
}
