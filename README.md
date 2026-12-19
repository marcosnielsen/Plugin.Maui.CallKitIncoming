# Plugin.Maui.CallKitIncoming

Tela de chamada nativa para **.NET MAUI**:

- **iOS:** CallKit (a tela de ligação do próprio iPhone, até com o celular bloqueado) + PushKit (push VoIP que acorda o app na hora).
- **Android:** notificação de chamada em tela cheia (estilo `CallStyle` no Android 12+), com toque em loop e vibração.

É um port para C# do [flutter_callkit_incoming](https://github.com/hiennguyen92/flutter_callkit_incoming) (MIT). Veja [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

> **Status: 0.1.0-alpha.** Ainda não foi testado em aparelho. Use para experimentar, não em produção.

## Como funciona

```
Backend ──► APNs (push VoIP)  ──► PushKit ──► CallKit (tela nativa do iPhone)
        └─► FCM (data message) ──► seu handler ──► ShowIncomingCallAsync ──► notificação em tela cheia (Android)
                                                                  │
                                    eventos Accept / Decline / Timeout / Ended ◄──┘
```

No iPhone, **o FCM não manda push VoIP**. O backend manda direto para o APNs, usando o token VoIP que o plugin entrega no evento `VoipTokenUpdated`.

## Instalação

1. Referencie o projeto `src/Plugin.Maui.CallKitIncoming` (o pacote NuGet vem depois).
2. No `MauiProgram.cs`:

```csharp
builder
    .UseMauiApp<App>()
    .UseCallKitIncoming();   // registra ICallKitIncoming e liga o PushKit no iOS
```

## Uso

```csharp
var callKit = CallKitIncoming.Current; // ou injete ICallKitIncoming

callKit.CallEventReceived += (_, e) =>
{
    switch (e.Type)
    {
        case CallEventType.Accept:
            // abrir a tela do atendimento / conectar o WebRTC
            break;
        case CallEventType.Decline:
        case CallEventType.Timeout:
            // avisar o backend
            break;
        case CallEventType.AudioSessionActivated:
            // iOS: só agora é seguro ligar o áudio do WebRTC
            break;
        case CallEventType.VoipTokenUpdated:
            // iOS: mandar e.Data["voipToken"] para o backend
            break;
    }
};

await callKit.RequestNotificationPermissionAsync();

await callKit.ShowIncomingCallAsync(new CallKitParams
{
    Id = Guid.NewGuid().ToString(),   // no iOS precisa ser UUID
    NameCaller = "Cliente Fulano",
    Handle = "Plantão Onix",
    AppName = "Onix Plantão",
    DurationMs = 30_000,
    Extra = { ["chamadoId"] = "1234" },
});
```

Eventos que acontecem antes de alguém assinar `CallEventReceived` (por exemplo, o app foi aberto pelo botão **Atender**) ficam guardados e são entregues ao primeiro assinante.

## Android

### Mostrar a chamada a partir do FCM

Mande uma **mensagem só de dados** (sem bloco `notification`) com prioridade alta e, no seu handler do FCM:

```csharp
await CallKitIncoming.Current.ShowIncomingCallAsync(CallKitParams.FromDictionary(message.Data));
```

`FromDictionary` lê as chaves `id`, `nameCaller`, `appName`, `avatar`, `handle`, `type` (`0`/`1` ou `audio`/`video`) e `duration` (ms). O resto vai para `Extra`.

### Abrir no atendimento

O botão **Atender** abre o app. Na `MainActivity`:

```csharp
protected override void OnCreate(Bundle? savedInstanceState)
{
    base.OnCreate(savedInstanceState);
    var accepted = CallKitIncomingImplementation.GetAcceptedCall(Intent);
    // se não for nulo, navegue direto para a tela da chamada
}
```

### Permissões

O plugin já declara `POST_NOTIFICATIONS`, `USE_FULL_SCREEN_INTENT`, `VIBRATE`, `WAKE_LOCK`, `DISABLE_KEYGUARD` e `TURN_SCREEN_ON`.

No **Android 14+** a tela cheia precisa de liberação do usuário (o Google só dá automático para apps de chamada e de alarme):

```csharp
if (!callKit.CanUseFullScreenIntent())
    await callKit.RequestFullScreenIntentPermissionAsync();
```

### Toque personalizado

Coloque o arquivo em `Resources/Raw` (ex.: `toque_plantao.mp3`) e use `Android = { RingtonePath = "toque_plantao" }`.

## iOS

### Configuração do projeto

1. Em `Platforms/iOS/Info.plist`, adicione os modos de segundo plano:

```xml
<key>UIBackgroundModes</key>
<array>
    <string>voip</string>
    <string>remote-notification</string>
</array>
```

2. Em `Entitlements.plist`, ligue o Push Notifications (`aps-environment`).
3. No portal da Apple, use uma chave de APNs (`.p8`), que serve para push normal e VoIP.

### A regra mais importante

**Todo push VoIP tem que virar uma chamada no CallKit.** Se o app receber um push VoIP e não mostrar a chamada, o iOS fecha o app e, se repetir, para de entregar pushes VoIP. O `VoipPushRegistry` sempre reporta a chamada, mesmo com payload incompleto. Não use push VoIP para acordar o app por outro motivo.

### Enviando o push VoIP pelo backend

```bash
curl -v --http2 \
  -H "authorization: bearer $JWT_APNS" \
  -H "apns-topic: SEU.BUNDLE.ID.voip" \
  -H "apns-push-type: voip" \
  -H "apns-priority: 10" \
  -H "apns-expiration: 0" \
  -d '{"id":"6f1c2a1e-6d3b-4b8e-9a51-1c2f3e4d5a6b","nameCaller":"Cliente Fulano","handle":"Plantão Onix","type":"0","duration":"30000","chamadoId":"1234"}' \
  https://api.push.apple.com/3/device/$VOIP_TOKEN
```

- `apns-topic` é o bundle id **+ `.voip`**.
- Em desenvolvimento use `api.sandbox.push.apple.com`.
- O `id` precisa ser UUID. Se não for, o plugin gera um e guarda o original em `Extra["originalId"]`.

Para outro formato de payload, troque o leitor:

```csharp
VoipPushRegistry.PayloadParser = data => new CallKitParams { Id = data["uuid"], NameCaller = data["cliente"] };
VoipPushRegistry.ConfigureCall = call => call.AppName = "Onix Plantão";
```

### Botão "Retornar" da chamada perdida

No seu `UNUserNotificationCenterDelegate`:

```csharp
(CallKitIncoming.Current as CallKitIncomingImplementation)?.HandleNotificationResponse(response);
```

## API

| Método | O que faz |
| --- | --- |
| `ShowIncomingCallAsync` | Mostra a chamada recebida |
| `ShowMissedCallNotificationAsync` | Mostra a notificação de chamada perdida |
| `HideIncomingCallAsync` | Esconde a chamada sem gerar evento (Android) |
| `StartCallAsync` | Registra uma chamada de saída |
| `SetCallConnectedAsync` | Marca a chamada como conectada |
| `EndCallAsync` / `EndAllCallsAsync` | Encerra uma ou todas as chamadas |
| `MuteCallAsync` / `HoldCallAsync` | Mudo e espera |
| `GetActiveCalls` | Chamadas ativas |
| `GetVoipPushToken` | Token VoIP do PushKit (iOS) |
| `RequestNotificationPermissionAsync` | Pede permissão de notificação |
| `CanUseFullScreenIntent` / `RequestFullScreenIntentPermissionAsync` | Tela cheia no Android 14+ |

## O que ainda falta (em relação ao original)

- [ ] Testar em aparelhos reais (Android 10–15, iOS 15–18)
- [ ] App de exemplo
- [ ] Android: integração com o Telecom (`ConnectionService` / Core-Telecom) para o sistema saber que há uma chamada em andamento
- [ ] Android: tela e notificação de chamada em andamento, chamada de saída
- [ ] Android: foto do contato (avatar) e logo na tela cheia
- [ ] Publicar no NuGet

## Licença

MIT. Veja [LICENSE](LICENSE).
