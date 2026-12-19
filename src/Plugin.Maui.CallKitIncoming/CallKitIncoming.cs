namespace Plugin.Maui.CallKitIncoming;

/// <summary>Ponto de acesso estático ao plugin.</summary>
public static class CallKitIncoming
{
    static ICallKitIncoming? current;

    /// <summary>Instância padrão para a plataforma atual.</summary>
    public static ICallKitIncoming Current => current ??= CreateDefault();

    /// <summary>Permite trocar a implementação (por exemplo, por um mock em testes).</summary>
    public static void SetCurrent(ICallKitIncoming implementation) => current = implementation;

    static ICallKitIncoming CreateDefault() =>
#if ANDROID || IOS
        new CallKitIncomingImplementation();
#else
        new UnsupportedCallKitIncoming();
#endif
}

/// <summary>
/// Base com a fila de eventos. Eventos disparados sem nenhum assinante ficam guardados
/// e são entregues a quem assinar primeiro, para não perder o "Atender" que abriu o app.
/// </summary>
public abstract class CallKitIncomingBase : ICallKitIncoming
{
    readonly object gate = new();
    readonly Queue<CallEvent> pending = new();
    readonly Dictionary<string, CallKitParams> activeCalls = new(StringComparer.OrdinalIgnoreCase);
    EventHandler<CallEvent>? handlers;

    /// <summary>Quantos eventos no máximo ficam guardados sem assinante.</summary>
    protected virtual int MaxPendingEvents => 32;

    public event EventHandler<CallEvent>? CallEventReceived
    {
        add
        {
            CallEvent[] toFlush;
            lock (gate)
            {
                handlers += value;
                toFlush = pending.ToArray();
                pending.Clear();
            }
            foreach (var e in toFlush)
                value?.Invoke(this, e);
        }
        remove
        {
            lock (gate)
                handlers -= value;
        }
    }

    /// <summary>Dispara um evento (ou guarda na fila se ninguém assinou ainda).</summary>
    protected internal void Raise(CallEventType type, CallKitParams? call = null, IReadOnlyDictionary<string, string>? data = null)
    {
        var e = new CallEvent(type, call?.Clone(), data);
        EventHandler<CallEvent>? h;
        lock (gate)
        {
            h = handlers;
            if (h is null)
            {
                pending.Enqueue(e);
                while (pending.Count > MaxPendingEvents)
                    pending.Dequeue();
                return;
            }
        }
        h.Invoke(this, e);
    }

    protected internal void AddActiveCall(CallKitParams call)
    {
        lock (gate)
            activeCalls[call.Id] = call;
    }

    protected internal CallKitParams? FindActiveCall(string id)
    {
        lock (gate)
            return activeCalls.TryGetValue(id, out var c) ? c : null;
    }

    protected internal CallKitParams? RemoveActiveCall(string id)
    {
        lock (gate)
            return activeCalls.Remove(id, out var c) ? c : null;
    }

    protected internal void ClearActiveCalls()
    {
        lock (gate)
            activeCalls.Clear();
    }

    public IReadOnlyList<CallKitParams> GetActiveCalls()
    {
        lock (gate)
            return activeCalls.Values.Select(c => c.Clone()).ToList();
    }

    public abstract Task ShowIncomingCallAsync(CallKitParams call);
    public abstract Task ShowMissedCallNotificationAsync(CallKitParams call);
    public abstract Task HideIncomingCallAsync(CallKitParams call);
    public abstract Task StartCallAsync(CallKitParams call);
    public abstract Task SetCallConnectedAsync(string id);
    public abstract Task EndCallAsync(string id);
    public abstract Task EndAllCallsAsync();
    public abstract Task MuteCallAsync(string id, bool isMuted = true);
    public abstract Task HoldCallAsync(string id, bool isOnHold = true);
    public abstract string GetVoipPushToken();
    public abstract Task<bool> RequestNotificationPermissionAsync();
    public abstract bool CanUseFullScreenIntent();
    public abstract Task RequestFullScreenIntentPermissionAsync();
}

#if !ANDROID && !IOS
sealed class UnsupportedCallKitIncoming : CallKitIncomingBase
{
    static Exception NotSupported() =>
        new PlatformNotSupportedException("Plugin.Maui.CallKitIncoming só funciona em Android e iOS.");

    public override Task ShowIncomingCallAsync(CallKitParams call) => throw NotSupported();
    public override Task ShowMissedCallNotificationAsync(CallKitParams call) => throw NotSupported();
    public override Task HideIncomingCallAsync(CallKitParams call) => throw NotSupported();
    public override Task StartCallAsync(CallKitParams call) => throw NotSupported();
    public override Task SetCallConnectedAsync(string id) => throw NotSupported();
    public override Task EndCallAsync(string id) => throw NotSupported();
    public override Task EndAllCallsAsync() => throw NotSupported();
    public override Task MuteCallAsync(string id, bool isMuted = true) => throw NotSupported();
    public override Task HoldCallAsync(string id, bool isOnHold = true) => throw NotSupported();
    public override string GetVoipPushToken() => string.Empty;
    public override Task<bool> RequestNotificationPermissionAsync() => Task.FromResult(false);
    public override bool CanUseFullScreenIntent() => false;
    public override Task RequestFullScreenIntentPermissionAsync() => Task.CompletedTask;
}
#endif
