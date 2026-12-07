using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;

namespace Plugin.Maui.CallKitIncoming;

public static class AppHostBuilderExtensions
{
    /// <summary>
    /// Registra o plugin no contêiner de injeção de dependência como <see cref="ICallKitIncoming"/>.
    /// No iOS também liga o PushKit (VoIP) se <paramref name="enableVoipPush"/> for true.
    /// </summary>
    public static MauiAppBuilder UseCallKitIncoming(this MauiAppBuilder builder, bool enableVoipPush = true)
    {
        builder.Services.AddSingleton(_ => CallKitIncoming.Current);
#if IOS
        if (enableVoipPush)
            VoipPushRegistry.Register();
#endif
        return builder;
    }
}
