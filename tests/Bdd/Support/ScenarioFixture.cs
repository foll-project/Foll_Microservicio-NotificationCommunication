using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Sprint.Bdd;

public abstract class ScenarioFixture : IDisposable
{
    protected const string SigningKey = "bdd-only-signing-key-never-used-outside-testserver-123";
    protected const string InternalKey = "bdd-only-background-key-never-used-outside-testserver";
    protected const string Rejection = "BDD: operacion rechazada";
    private IHost? _host;
    private HttpClient? _client;
    private HttpResponseMessage? _response;
    protected HttpMethod Method = HttpMethod.Get;
    protected string Path = "";
    protected object? Body;
    protected bool Authenticate = true;
    protected bool UseServiceKey;
    protected Action<JsonElement>? Contract;
    protected Action VerifyDependencies = () => { };
    protected Func<Task>? DomainOperation;
    protected Action<Exception?>? VerifyDomain;
    private Exception? _domainException;
    public string Result { get; private set; } = "";

    public abstract void Prepare(string operation, bool valid);
    protected abstract Assembly ControllerAssembly { get; }
    protected abstract void Register(IServiceCollection services);

    public async Task ExecuteAsync()
    {
        if (DomainOperation is not null)
        {
            try { await DomainOperation(); }
            catch (Exception exception) { _domainException = exception; }
            Result = _domainException is null ? "aceptado" : "rechazado";
            return;
        }

        _host = new HostBuilder().ConfigureWebHost(web => web.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["InternalApi:BackgroundQueryKey"] = InternalKey,
                        ["InternalApi:EmergencyAssignmentKey"] = InternalKey
                    }).Build());
                services.AddControllers().ConfigureApplicationPartManager(parts =>
                {
                    parts.ApplicationParts.Clear();
                    parts.ApplicationParts.Add(new AssemblyPart(ControllerAssembly));
                });
                services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                    .AddJwtBearer(options => options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(SigningKey)),
                        ValidateAudience = false, ValidateIssuer = false, ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero
                    });
                services.AddAuthorization();
                Register(services);
            })
            .Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();
                app.UseEndpoints(endpoints => endpoints.MapControllers());
            })).Start();
        _client = _host.GetTestClient();
        if (Authenticate)
        {
            var now = DateTime.UtcNow;
            var token = new JwtSecurityToken(claims:
                [new Claim("userId", "7"), new Claim("firstName", "Ana"), new Claim("lastName", "Perez")],
                notBefore: now.AddMinutes(-1), expires: now.AddMinutes(5),
                signingCredentials: new SigningCredentials(
                    new SymmetricSecurityKey(Encoding.ASCII.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256));
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        }
        if (UseServiceKey) _client.DefaultRequestHeaders.Add("X-Foll-Service-Key", InternalKey);
        using var request = new HttpRequestMessage(Method, Path);
        if (Body is not null) request.Content = JsonContent.Create(Body);
        _response = await _client.SendAsync(request);
        Result = ((int)_response.StatusCode).ToString();
    }

    public async Task VerifyAsync()
    {
        if (DomainOperation is not null)
        {
            Assert.NotNull(VerifyDomain);
            VerifyDomain(_domainException);
        }
        else
        {
            Assert.NotNull(_response);
            if (Contract is not null)
            {
                using var json = JsonDocument.Parse(await _response.Content.ReadAsStringAsync());
                Contract(json.RootElement);
            }
        }
        VerifyDependencies();
    }

    public void Dispose()
    {
        _response?.Dispose();
        _client?.Dispose();
        _host?.Dispose();
    }
}

