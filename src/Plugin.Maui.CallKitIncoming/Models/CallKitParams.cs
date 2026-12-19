using System.Globalization;

namespace Plugin.Maui.CallKitIncoming;

/// <summary>Tipo da chamada.</summary>
public enum CallType
{
    Audio = 0,
    Video = 1,
}

/// <summary>
/// Dados de uma chamada. Equivale ao CallKitParams do flutter_callkit_incoming.
/// </summary>
public sealed class CallKitParams
{
    /// <summary>Identificador da chamada. No iOS precisa ser um UUID válido.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Nome exibido de quem está ligando.</summary>
    public string? NameCaller { get; set; }

    /// <summary>Nome do app (aparece na tela do CallKit no iOS).</summary>
    public string? AppName { get; set; }

    /// <summary>URL (http/https) da foto de quem liga. Usada no Android.</summary>
    public string? Avatar { get; set; }

    /// <summary>Número, e-mail ou identificador de quem liga.</summary>
    public string? Handle { get; set; }

    public CallType Type { get; set; } = CallType.Audio;

    /// <summary>Tempo tocando antes de virar chamada perdida, em milissegundos.</summary>
    public int DurationMs { get; set; } = 30_000;

    /// <summary>Preenchido pelo plugin quando o usuário atende.</summary>
    public bool IsAccepted { get; set; }

    public NotificationParams? MissedCallNotification { get; set; }

    /// <summary>Dados livres que voltam em todos os eventos (ex.: id do plantão, URL da sala).</summary>
    public Dictionary<string, string> Extra { get; set; } = new();

    public AndroidParams Android { get; set; } = new();

    public IosParams Ios { get; set; } = new();

    /// <summary>
    /// Monta os parâmetros a partir dos dados de um push (FCM data message ou payload do PushKit).
    /// Chaves reconhecidas: id, nameCaller, appName, avatar, handle, type, duration.
    /// Qualquer outra chave vai para <see cref="Extra"/>.
    /// </summary>
    public static CallKitParams FromDictionary(IDictionary<string, string> data)
    {
        var p = new CallKitParams();
        foreach (var (key, value) in data)
        {
            switch (key)
            {
                case "id": p.Id = value; break;
                case "nameCaller": p.NameCaller = value; break;
                case "appName": p.AppName = value; break;
                case "avatar": p.Avatar = value; break;
                case "handle": p.Handle = value; break;
                case "type":
                    p.Type = value == "1" || value.Equals("video", StringComparison.OrdinalIgnoreCase)
                        ? CallType.Video
                        : CallType.Audio;
                    break;
                case "duration":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms))
                        p.DurationMs = ms;
                    break;
                default:
                    p.Extra[key] = value;
                    break;
            }
        }
        return p;
    }

    /// <summary>Converte de volta para dicionário (útil para logs ou para mandar ao backend).</summary>
    public Dictionary<string, string> ToDictionary()
    {
        var d = new Dictionary<string, string>(Extra)
        {
            ["id"] = Id,
            ["type"] = ((int)Type).ToString(CultureInfo.InvariantCulture),
            ["duration"] = DurationMs.ToString(CultureInfo.InvariantCulture),
            ["isAccepted"] = IsAccepted ? "true" : "false",
        };
        if (NameCaller is not null) d["nameCaller"] = NameCaller;
        if (AppName is not null) d["appName"] = AppName;
        if (Avatar is not null) d["avatar"] = Avatar;
        if (Handle is not null) d["handle"] = Handle;
        return d;
    }

    internal CallKitParams Clone()
    {
        var c = (CallKitParams)MemberwiseClone();
        c.Extra = new Dictionary<string, string>(Extra);
        return c;
    }
}

/// <summary>Configuração da notificação de chamada perdida.</summary>
public sealed class NotificationParams
{
    public bool ShowNotification { get; set; } = true;

    /// <summary>Texto da notificação. Padrão: "Chamada perdida".</summary>
    public string? Subtitle { get; set; }

    /// <summary>Mostra o botão de retornar a ligação (gera o evento <see cref="CallEventType.Callback"/>).</summary>
    public bool IsShowCallback { get; set; } = true;

    public string? CallbackText { get; set; }
}

/// <summary>Opções só do Android.</summary>
public sealed class AndroidParams
{
    /// <summary>Abre a tela cheia de chamada direto (mesmo com o celular bloqueado).</summary>
    public bool IsFullScreen { get; set; } = true;

    /// <summary>Mostra o handle (número) abaixo do nome.</summary>
    public bool IsShowCallId { get; set; } = true;

    /// <summary>Cor de fundo da tela de chamada, ex.: "#0955fa".</summary>
    public string BackgroundColor { get; set; } = "#0955fa";

    /// <summary>Cor de destaque da notificação, ex.: "#4CAF50".</summary>
    public string ActionColor { get; set; } = "#4CAF50";

    public string TextColor { get; set; } = "#ffffff";

    /// <summary>
    /// Nome de um arquivo em Resources/Raw (sem extensão) para o toque.
    /// Vazio ou "system_ringtone_default" usa o toque padrão do aparelho.
    /// </summary>
    public string? RingtonePath { get; set; }

    public string IncomingCallNotificationChannelName { get; set; } = "Chamadas recebidas";

    public string MissedCallNotificationChannelName { get; set; } = "Chamadas perdidas";

    public string TextAccept { get; set; } = "Atender";

    public string TextDecline { get; set; } = "Recusar";

    /// <summary>Marca a pessoa como importante (afeta a prioridade no Android 14+).</summary>
    public bool IsImportant { get; set; } = true;

    public bool IsBot { get; set; }
}

/// <summary>Opções só do iOS.</summary>
public sealed class IosParams
{
    /// <summary>Nome de uma imagem do bundle (template, monocromática) mostrada no CallKit.</summary>
    public string? IconName { get; set; }

    /// <summary>"generic", "number" ou "email".</summary>
    public string HandleType { get; set; } = "generic";

    public bool SupportsVideo { get; set; } = true;
    public int MaximumCallGroups { get; set; } = 2;
    public int MaximumCallsPerCallGroup { get; set; } = 1;
    public bool SupportsDtmf { get; set; } = true;
    public bool SupportsHolding { get; set; } = true;
    public bool SupportsGrouping { get; set; }
    public bool SupportsUngrouping { get; set; }

    /// <summary>Mostra a chamada no histórico do app Telefone.</summary>
    public bool IncludesCallsInRecents { get; set; } = true;

    /// <summary>Arquivo de som no bundle (ex.: "toque.caf"). Vazio usa o toque do sistema.</summary>
    public string? RingtonePath { get; set; }

    /// <summary>Configura a AVAudioSession (playAndRecord / voiceChat) ao atender.</summary>
    public bool ConfigureAudioSession { get; set; } = true;
}
