namespace Plugin.Maui.CallKitIncoming;

/// <summary>
/// Tela de chamada nativa: CallKit no iOS e notificação de chamada em tela cheia no Android.
/// </summary>
public interface ICallKitIncoming
{
    /// <summary>
    /// Disparado em toda mudança de estado de chamada. Eventos que acontecem antes de alguém
    /// assinar (por exemplo, o app foi aberto pelo botão "Atender") ficam guardados e são
    /// entregues ao primeiro assinante.
    /// </summary>
    event EventHandler<CallEvent>? CallEventReceived;

    /// <summary>Mostra a tela de chamada recebida.</summary>
    Task ShowIncomingCallAsync(CallKitParams call);

    /// <summary>Mostra só a notificação de chamada perdida.</summary>
    Task ShowMissedCallNotificationAsync(CallKitParams call);

    /// <summary>Esconde a tela/notificação de chamada recebida sem gerar evento (Android).</summary>
    Task HideIncomingCallAsync(CallKitParams call);

    /// <summary>Registra uma chamada de saída no sistema.</summary>
    Task StartCallAsync(CallKitParams call);

    /// <summary>Marca a chamada como conectada (começa a contar o tempo no CallKit).</summary>
    Task SetCallConnectedAsync(string id);

    Task EndCallAsync(string id);

    Task EndAllCallsAsync();

    Task MuteCallAsync(string id, bool isMuted = true);

    Task HoldCallAsync(string id, bool isOnHold = true);

    /// <summary>Chamadas que o plugin considera ativas.</summary>
    IReadOnlyList<CallKitParams> GetActiveCalls();

    /// <summary>iOS: token VoIP do PushKit (hex). Vazio no Android.</summary>
    string GetVoipPushToken();

    /// <summary>Pede permissão de notificação (Android 13+ e iOS).</summary>
    Task<bool> RequestNotificationPermissionAsync();

    /// <summary>Android 14+: se o app pode abrir a tela cheia de chamada. Sempre true no iOS.</summary>
    bool CanUseFullScreenIntent();

    /// <summary>Android 14+: abre a tela de configuração para liberar a tela cheia.</summary>
    Task RequestFullScreenIntentPermissionAsync();
}
