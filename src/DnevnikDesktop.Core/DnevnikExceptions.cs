using System.Net;

namespace DnevnikDesktop.Core;

/// <summary>Базовая ошибка приложения. Текст безопасен для показа пользователю и не содержит токенов.</summary>
public class DnevnikException : Exception
{
    public DnevnikException(string message) : base(message)
    {
    }

    public DnevnikException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}

/// <summary>Ошибка официального REST API.</summary>
public class DnevnikApiException : DnevnikException
{
    public DnevnikApiException(
        string message,
        HttpStatusCode? statusCode = null,
        string? apiErrorType = null,
        string? correlationId = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ApiErrorType = apiErrorType;
        CorrelationId = correlationId;
    }

    public HttpStatusCode? StatusCode { get; }

    public string? ApiErrorType { get; }

    public string? CorrelationId { get; }
}

/// <summary>Ошибка входа: неверные данные, капча, недоступность формы и т.п.</summary>
public class DnevnikAuthException : DnevnikException
{
    public DnevnikAuthException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>Дневник.ру требует ввод кода с картинки. Пароль при этом повторно не сохраняется.</summary>
public sealed class CaptchaRequiredException : DnevnikAuthException
{
    public CaptchaRequiredException(string message, string? captchaId, byte[]? imageBytes)
        : base(message)
    {
        CaptchaId = captchaId;
        ImageBytes = imageBytes;
    }

    public string? CaptchaId { get; }

    public byte[]? ImageBytes { get; }

    public bool HasImage => ImageBytes is { Length: > 0 };
}
