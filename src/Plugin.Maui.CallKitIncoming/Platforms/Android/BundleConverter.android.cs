using Android.OS;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>Leva os dados da chamada dentro de Intents (Bundle só de strings).</summary>
static class BundleConverter
{
    const string AndroidPrefix = "__android.";
    const string MissedPrefix = "__missed.";

    public static Bundle ToBundle(CallKitParams call)
    {
        var bundle = new Bundle();
        foreach (var (k, v) in call.ToDictionary())
            bundle.PutString(k, v);

        var a = call.Android;
        bundle.PutString(AndroidPrefix + "bg", a.BackgroundColor);
        bundle.PutString(AndroidPrefix + "action", a.ActionColor);
        bundle.PutString(AndroidPrefix + "text", a.TextColor);
        bundle.PutString(AndroidPrefix + "accept", a.TextAccept);
        bundle.PutString(AndroidPrefix + "decline", a.TextDecline);
        bundle.PutString(AndroidPrefix + "showId", a.IsShowCallId ? "1" : "0");
        bundle.PutString(AndroidPrefix + "fullScreen", a.IsFullScreen ? "1" : "0");
        bundle.PutString(AndroidPrefix + "channelIncoming", a.IncomingCallNotificationChannelName);
        bundle.PutString(AndroidPrefix + "channelMissed", a.MissedCallNotificationChannelName);

        if (call.MissedCallNotification is { } m)
        {
            bundle.PutString(MissedPrefix + "show", m.ShowNotification ? "1" : "0");
            bundle.PutString(MissedPrefix + "callback", m.IsShowCallback ? "1" : "0");
            if (m.Subtitle is not null) bundle.PutString(MissedPrefix + "subtitle", m.Subtitle);
            if (m.CallbackText is not null) bundle.PutString(MissedPrefix + "callbackText", m.CallbackText);
        }
        return bundle;
    }

    public static CallKitParams ToParams(Bundle bundle)
    {
        var plain = new Dictionary<string, string>();
        var android = new Dictionary<string, string>();
        var missed = new Dictionary<string, string>();

        foreach (var key in bundle.KeySet() ?? Array.Empty<string>())
        {
            var value = bundle.GetString(key);
            if (value is null)
                continue;

            if (key.StartsWith(AndroidPrefix, StringComparison.Ordinal))
                android[key[AndroidPrefix.Length..]] = value;
            else if (key.StartsWith(MissedPrefix, StringComparison.Ordinal))
                missed[key[MissedPrefix.Length..]] = value;
            else
                plain[key] = value;
        }

        var accepted = plain.Remove("isAccepted", out var acc) && acc == "true";
        var call = CallKitParams.FromDictionary(plain);
        call.IsAccepted = accepted;

        var a = call.Android;
        if (android.TryGetValue("bg", out var v)) a.BackgroundColor = v;
        if (android.TryGetValue("action", out v)) a.ActionColor = v;
        if (android.TryGetValue("text", out v)) a.TextColor = v;
        if (android.TryGetValue("accept", out v)) a.TextAccept = v;
        if (android.TryGetValue("decline", out v)) a.TextDecline = v;
        if (android.TryGetValue("showId", out v)) a.IsShowCallId = v == "1";
        if (android.TryGetValue("fullScreen", out v)) a.IsFullScreen = v == "1";
        if (android.TryGetValue("channelIncoming", out v)) a.IncomingCallNotificationChannelName = v;
        if (android.TryGetValue("channelMissed", out v)) a.MissedCallNotificationChannelName = v;

        if (missed.Count > 0)
        {
            call.MissedCallNotification = new NotificationParams
            {
                ShowNotification = !missed.TryGetValue("show", out v) || v == "1",
                IsShowCallback = !missed.TryGetValue("callback", out v) || v == "1",
                Subtitle = missed.GetValueOrDefault("subtitle"),
                CallbackText = missed.GetValueOrDefault("callbackText"),
            };
        }
        return call;
    }
}
