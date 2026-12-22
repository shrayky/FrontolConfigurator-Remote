using MessagePack;

namespace Domain.RemoteDesktop.Dto;

/// <summary>
/// Результат действия remote-модуля для окна оператора.
/// </summary>
[MessagePackObject]
public class RemoteActionResult
{
    public const string FrontolAdmin = "frontolAdmin";

    public const string FrontolDbFolder = "frontolDbFolder";

    [Key("sessionId")]
    public Guid SessionId { get; set; }

    [Key("action")]
    public string Action { get; set; } = string.Empty;

    [Key("success")]
    public bool Success { get; set; }

    [Key("error")]
    public string Error { get; set; } = string.Empty;
}
