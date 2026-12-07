namespace Plugin.Maui.CallKitIncoming;

/// <summary>Eventos emitidos pelo plugin (mesmos nomes do flutter_callkit_incoming).</summary>
public enum CallEventType
{
    /// <summary>A tela de chamada recebida foi mostrada.</summary>
    Incoming,
    /// <summary>Uma chamada de saída foi iniciada com <see cref="ICallKitIncoming.StartCallAsync"/>.</summary>
    Start,
    /// <summary>O usuário atendeu.</summary>
    Accept,
    /// <summary>O usuário recusou.</summary>
    Decline,
    /// <summary>A chamada terminou (depois de atendida).</summary>
    Ended,
    /// <summary>Tocou até o fim sem resposta (chamada perdida).</summary>
    Timeout,
    /// <summary>A chamada foi marcada como conectada.</summary>
    Connected,
    /// <summary>O usuário tocou em "retornar" na notificação de chamada perdida.</summary>
    Callback,
    ToggleHold,
    ToggleMute,
    ToggleDtmf,
    /// <summary>iOS: o CallKit ativou o áudio. Só agora é seguro iniciar o áudio do WebRTC.</summary>
    AudioSessionActivated,
    /// <summary>iOS: o CallKit desativou o áudio.</summary>
    AudioSessionDeactivated,
    /// <summary>iOS: o token VoIP do PushKit mudou. Mande para o seu backend.</summary>
    VoipTokenUpdated,
    /// <summary>iOS: o CallKit foi resetado pelo sistema. Encerre todas as chamadas.</summary>
    ProviderReset,
}

/// <summary>Um evento de chamada.</summary>
public sealed class CallEvent
{
    public CallEvent(CallEventType type, CallKitParams? call = null, IReadOnlyDictionary<string, string>? data = null)
    {
        Type = type;
        Call = call;
        Data = data ?? new Dictionary<string, string>();
    }

    public CallEventType Type { get; }

    /// <summary>A chamada envolvida (nulo em eventos gerais, como o token VoIP).</summary>
    public CallKitParams? Call { get; }

    /// <summary>Dados extras do evento, ex.: "isMuted", "isOnHold", "digits", "voipToken".</summary>
    public IReadOnlyDictionary<string, string> Data { get; }

    public DateTimeOffset Timestamp { get; } = DateTimeOffset.UtcNow;

    public override string ToString() => $"{Type} id={Call?.Id}";
}
