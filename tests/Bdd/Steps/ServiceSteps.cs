using Reqnroll;
using Xunit;

namespace Sprint.Bdd;

[Binding]
public sealed class ServiceSteps : IDisposable
{
    private readonly ServiceFixture _fixture = new();
    private static readonly Dictionary<(string Operation, string Context), bool> Conditions = new()
    {
        [("listar-notificaciones", "usuario autenticado")] = true,
        [("listar-notificaciones", "solicitud anonima")] = false,
        [("consultar-notificacion", "notificacion del usuario autenticado")] = true,
        [("consultar-notificacion", "notificacion de otro usuario")] = false,
        [("estado-entrega", "estado de notificacion propia")] = true,
        [("estado-entrega", "estado de notificacion ajena")] = false,
        [("marcar-leida", "notificacion propia pendiente de lectura")] = true,
        [("marcar-leida", "notificacion ajena pendiente de lectura")] = false,
        [("confirmar-atencion", "notificacion propia pendiente de atencion")] = true,
        [("confirmar-atencion", "notificacion ajena pendiente de atencion")] = false,
        [("registrar-token", "token push no vacio")] = true,
        [("registrar-token", "token push vacio")] = false,
        [("listar-tokens", "dueno de tokens autenticado")] = true,
        [("listar-tokens", "consulta anonima de tokens")] = false,
        [("desactivar-token", "token del usuario autenticado")] = true,
        [("desactivar-token", "token de otro usuario")] = false,
    };

    [Given(@"la funcionalidad ""([^""]*)"" en el contexto ""([^""]*)""")]
    public void Prepare(string operation, string context)
    {
        Assert.True(Conditions.TryGetValue((operation, context), out var valid),
            $"Contexto desconocido: {operation} / {context}");
        _fixture.Prepare(operation, valid);
    }

    [When("ejecuto la funcionalidad")]
    public Task Execute() => _fixture.ExecuteAsync();

    [Then(@"el resultado es ""([^""]*)""")]
    public void Result(string expected) => Assert.Equal(expected, _fixture.Result);

    [Then("se verifica el contrato y las interacciones")]
    public Task Verify() => _fixture.VerifyAsync();

    public void Dispose() => _fixture.Dispose();
}

