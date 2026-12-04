using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Up321.Contracts;

namespace Up321.Desktop;

internal sealed class SchoolApi : IDisposable
{
    private HttpClient _http = NewSession();

    public Task<UserSession> SignInAsync(string login, string password) =>
        ReadAsync<UserSession>(HttpMethod.Post, "login", new SignIn(login, password));

    public async Task<UserSession> StudentAsync()
    {
        await SendAsync(HttpMethod.Get, "health", null);
        return await ReadAsync<UserSession>(HttpMethod.Post, "student", null);
    }

    public Task<T> GetAsync<T>(string path) => ReadAsync<T>(HttpMethod.Get, path, null);
    public Task PostAsync(string path, object request) => SendAsync(HttpMethod.Post, path, request);

    public async Task LogoutAsync()
    {
        try { await SendAsync(HttpMethod.Post, "logout", null); }
        catch (ApiException) { }
        finally
        {
            _http.Dispose();
            _http = NewSession();
        }
    }

    private async Task<T> ReadAsync<T>(HttpMethod method, string path, object? body)
    {
        using var response = await RequestAsync(method, path, body);
        try
        {
            return await response.Content.ReadFromJsonAsync<T>()
                ?? throw new ApiException("Сервер вернул пустой ответ.");
        }
        catch (JsonException)
        {
            throw new ApiException("Сервер вернул данные в неожиданном формате.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            throw ConnectionError();
        }
    }

    private async Task SendAsync(HttpMethod method, string path, object? body)
    {
        using var response = await RequestAsync(method, path, body);
    }

    private async Task<HttpResponseMessage> RequestAsync(HttpMethod method, string path, object? body)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            var response = await _http.SendAsync(request);
            if (response.IsSuccessStatusCode) return response;

            using (response)
            {
                var message = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => path == "login" ? "Неверный логин или пароль." : "Сеанс завершён. Войдите снова.",
                    HttpStatusCode.Forbidden => "Недостаточно прав для этой операции.",
                    _ => "Не удалось выполнить запрос. Проверьте введённые данные."
                };
                try { message = (await response.Content.ReadFromJsonAsync<ApiError>())?.Message ?? message; }
                catch (JsonException) { }
                catch (NotSupportedException) { }
                throw new ApiException(message, response.StatusCode == HttpStatusCode.Unauthorized && path != "login");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            throw ConnectionError();
        }
    }

    private static ApiException ConnectionError() =>
        new("Сервер приложения недоступен. Проверьте, запущен ли Up321.Server.");

    private static HttpClient NewSession()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true };
        var address = Environment.GetEnvironmentVariable("UP321_API_URL") ?? "http://127.0.0.1:5269/api/";
        return new HttpClient(handler) { BaseAddress = new Uri(address.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(15) };
    }

    public void Dispose() => _http.Dispose();
}

internal sealed class ApiException(string message, bool sessionExpired = false) : Exception(message)
{
    public bool SessionExpired { get; } = sessionExpired;
}

