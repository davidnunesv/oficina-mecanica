using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Oficina.Application.DTOs.OrdensServico;
using Oficina.Domain.Entities;
using Oficina.IntegrationTests.Persistence;
using Xunit;

namespace Oficina.IntegrationTests.Http;

[Collection("SqlServerIntegration")]
public sealed class AberturaOrdemServicoHttpTests(SqlServerTestDatabase database)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeveAbrirComItensOuRecusarSemGravarSeAPecaNaoExiste(
        bool pecaExiste)
    {
        var cliente = SqlServerTestDatabase.NovoCliente();
        var veiculo = SqlServerTestDatabase.NovoVeiculo(cliente.Id);
        var servico = new Servico("Revisão", "Revisão dos freios", 120m);
        var peca = new PecaInsumo("Filtro", 40m);

        try
        {
            await using (var db = database.CreateContext())
            {
                db.Clientes.Add(cliente);
                db.Veiculos.Add(veiculo);
                db.Servicos.Add(servico);
                db.PecasInsumos.Add(peca);
                await db.SaveChangesAsync();
            }

            using var factory = new OficinaApiFactory(database);
            using var admin = factory.CriarClienteAutenticado("Admin");

            var pedido = new
            {
                clienteId = cliente.Id,
                veiculoId = veiculo.Id,
                servicos = new[]
                {
                    new { servicoId = servico.Id, quantidade = 2 }
                },
                pecas = new[]
                {
                    new { pecaId = pecaExiste ? peca.Id : Guid.NewGuid() }
                }
            };

            using var resposta = await admin.PostAsJsonAsync(
                "/api/ordens-servico", pedido);

            if (!pecaExiste)
            {
                Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);

                await using var db = database.CreateContext();
                Assert.False(await db.OrdensServico.AnyAsync(
                    os => os.VeiculoId == veiculo.Id));

                return;
            }

            Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);

            var criada = await resposta.Content.ReadFromJsonAsync<OsCriada>();
            Assert.NotNull(criada);
            Assert.NotEqual(Guid.Empty, criada.Id);

            using var proprietario = factory.CriarClienteAutenticado(
                "Cliente", cliente.Id);

            var detalhe = await proprietario.GetFromJsonAsync<OrdemServicoDetalheDto>(
                $"/api/acompanhamento/{criada.Id}");

            Assert.NotNull(detalhe);
            Assert.Equal(criada.Id, detalhe.Id);
            Assert.Equal("Recebida", detalhe.Status);
            Assert.Null(detalhe.Orcamento);

            var itemServico = Assert.Single(detalhe.Servicos);
            Assert.Equal(servico.Id, itemServico.ServicoId);
            Assert.Equal(2, itemServico.Quantidade);
            Assert.Equal(120m, itemServico.PrecoAplicado);

            var itemPeca = Assert.Single(detalhe.Pecas);
            Assert.Equal(peca.Id, itemPeca.PecaInsumoId);
            Assert.Equal(40m, itemPeca.PrecoAplicado);
        }
        finally
        {
            await using var db = database.CreateContext();

            var ordensDoTeste = await db.OrdensServico
                .Where(os => os.VeiculoId == veiculo.Id)
                .Select(os => os.Id)
                .ToListAsync();

            foreach (var id in ordensDoTeste)
                await database.CleanupAsync(ordemServicoId: id);

            await database.CleanupAsync(
                clienteId: cliente.Id,
                veiculoId: veiculo.Id,
                servicoId: servico.Id,
                pecaId: peca.Id);
        }
    }

    private sealed record OsCriada(Guid Id);
}