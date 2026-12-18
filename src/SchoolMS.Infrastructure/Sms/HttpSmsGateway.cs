using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SchoolMS.Application.Messaging;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Infrastructure.Sms;

/// <summary>
/// Generic HTTP gateway for Pakistani SMS providers. The URL (and optional POST body) come from
/// SMS settings with {to}, {message} and {sender} placeholders, so most providers work without code.
/// </summary>
public sealed class HttpSmsGateway(IHttpClientFactory httpFactory, ILogger<HttpSmsGateway> logger) : ISmsGateway
{
    public const string ClientName = "sms";

    public SmsProvider Provider => SmsProvider.Http;

    public static string Fill(string template, IReadOnlyDictionary<string, string> values, Func<string, string> encode)
    {
        var result = template;
        foreach (var (key, value) in values)
            result = result.Replace("{" + key + "}", encode(value), StringComparison.OrdinalIgnoreCase);
        return result;
    }

    public async Task<SmsSendResult> SendAsync(string mobile, string text, SmsSettings settings, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.UrlTemplate)) return new SmsSendResult(SmsSendOutcome.NotConfigured, "The SMS provider URL is not set.");
        var values = new Dictionary<string, string>
        {
            ["to"] = settings.InternationalFormat ? SmsText.International(mobile) : mobile,
            ["message"] = text,
            ["sender"] = settings.SenderId ?? "",
        };

        using var request = new HttpRequestMessage();
        request.RequestUri = new Uri(Fill(settings.UrlTemplate, values, Uri.EscapeDataString));
        if (!string.IsNullOrWhiteSpace(settings.PostBodyTemplate))
        {
            var body = settings.PostBodyTemplate.Trim();
            var json = body.StartsWith('{') || body.StartsWith('[');
            request.Method = HttpMethod.Post;
            request.Content = json
                ? new StringContent(Fill(body, values, v => JsonEncodedText.Encode(v).ToString()), Encoding.UTF8, "application/json")
                : new StringContent(Fill(body, values, Uri.EscapeDataString), Encoding.UTF8, "application/x-www-form-urlencoded");
        }
        else
        {
            request.Method = HttpMethod.Get;
        }

        try
        {
            using var response = await httpFactory.CreateClient(ClientName).SendAsync(request, ct);
            var content = await response.Content.ReadAsStringAsync(ct);
            var snippet = content.Length > 300 ? content[..300] : content;
            if ((int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
                return new SmsSendResult(SmsSendOutcome.Transient, $"Provider error {(int)response.StatusCode}: {snippet}");
            if (!response.IsSuccessStatusCode)
                return new SmsSendResult(SmsSendOutcome.Rejected, $"Provider refused ({(int)response.StatusCode}): {snippet}");
            if (!string.IsNullOrWhiteSpace(settings.SuccessMarker) && !content.Contains(settings.SuccessMarker, StringComparison.OrdinalIgnoreCase))
                return new SmsSendResult(SmsSendOutcome.Rejected, $"Unexpected provider response: {snippet}");
            return SmsSendResult.Ok(snippet.Trim());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Offline, DNS failure or timeout: try again later.
            logger.LogInformation("SMS provider not reachable: {Error}", ex.Message);
            return new SmsSendResult(SmsSendOutcome.Transient, "Provider not reachable (offline?): " + ex.Message);
        }
    }
}
