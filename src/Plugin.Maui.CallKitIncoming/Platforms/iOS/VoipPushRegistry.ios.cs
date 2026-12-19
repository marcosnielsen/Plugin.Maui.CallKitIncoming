using CoreFoundation;
using Foundation;
using PushKit;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>
/// Recebe pushes VoIP do PushKit e mostra a chamada no CallKit na hora.
///
/// Regra da Apple: todo push VoIP TEM que virar uma chamada reportada ao CallKit
/// antes de o completion ser chamado. Se não, o iOS encerra o app e, se repetir,
/// para de entregar pushes VoIP para ele. Por isso este registro sempre reporta a
/// chamada, mesmo que o payload venha incompleto.
/// </summary>
public static class VoipPushRegistry
{
    static PKPushRegistry? registry;
    static RegistryDelegate? registryDelegate;

    /// <summary>
    /// Converte o payload do push em <see cref="CallKitParams"/>. O padrão lê as chaves de
    /// primeiro nível (id, nameCaller, handle, type, duration...) e põe o resto em Extra.
    /// Troque se o seu backend usa outro formato.
    /// </summary>
    public static Func<IDictionary<string, string>, CallKitParams> PayloadParser { get; set; } =
        CallKitParams.FromDictionary;

    /// <summary>
    /// Ajuste final dos parâmetros antes de reportar (ex.: AppName, ícone, toque).
    /// </summary>
    public static Action<CallKitParams>? ConfigureCall { get; set; }

    /// <summary>Liga o PushKit. O <c>UseCallKitIncoming()</c> já chama isto.</summary>
    public static void Register()
    {
        if (registry is not null)
            return;

        registryDelegate = new RegistryDelegate();
        registry = new PKPushRegistry(DispatchQueue.MainQueue)
        {
            Delegate = registryDelegate,
            DesiredPushTypes = new NSSet(PKPushType.Voip),
        };
    }

    static string ToHex(NSData data)
    {
        var bytes = data.ToArray();
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    sealed class RegistryDelegate : PKPushRegistryDelegate
    {
        public override void DidUpdatePushCredentials(PKPushRegistry registry, PKPushCredentials credentials, string type)
        {
            if (type != PKPushType.Voip.ToString())
                return;
            CallKitIncomingImplementation.Instance?.SetVoipPushToken(ToHex(credentials.Token));
        }

        public override void DidInvalidatePushToken(PKPushRegistry registry, string type)
        {
            if (type == PKPushType.Voip.ToString())
                CallKitIncomingImplementation.Instance?.SetVoipPushToken(string.Empty);
        }

        public override void DidReceiveIncomingPush(PKPushRegistry registry, PKPushPayload payload, string type, Action completion)
        {
            var data = new Dictionary<string, string>();
            foreach (var key in payload.DictionaryPayload.Keys)
            {
                var k = key.ToString();
                if (k == "aps")
                    continue;
                data[k] = payload.DictionaryPayload[key]?.ToString() ?? string.Empty;
            }

            CallKitParams call;
            try
            {
                call = PayloadParser(data);
            }
            catch
            {
                call = CallKitParams.FromDictionary(data);
            }

            if (!Guid.TryParse(call.Id, out _))
            {
                // Garante um UUID válido para não violar a regra do PushKit.
                call.Extra["originalId"] = call.Id;
                call.Id = Guid.NewGuid().ToString();
            }

            ConfigureCall?.Invoke(call);

            var impl = CallKitIncomingImplementation.Instance;
            if (impl is null)
            {
                completion();
                return;
            }

            impl.ReportIncomingCall(call, _ => completion());
        }
    }
}
