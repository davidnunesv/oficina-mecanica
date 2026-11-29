using Oficina.Application.Interfaces;
using Oficina.Domain.Entities;
using Oficina.Domain.Enums;

namespace Oficina.Application.UseCases.OrdensServico;

public sealed record ServicoSolicitado(Guid ServicoId, int Quantidade);

public sealed class AbrirOrdemServicoUseCase(
    IOrdemServicoRepository ordens,
    IClienteRepository clientes,
    IVeiculoRepository veiculos,
    IServicoRepository servicos,
    IPecaInsumoRepository pecas)
{
    public async Task<Guid> ExecuteAsync(Guid clienteId, Guid veiculoId, IReadOnlyList<ServicoSolicitado> servicosSolicitados, IReadOnlyList<Guid> pecaIds, CancellationToken ct = default)
    {
        if (clienteId == Guid.Empty || veiculoId == Guid.Empty)
            throw new ArgumentException("Informe os identificadores do cliente e do veículo.");

        var cliente = await clientes.GetByIdAsync(clienteId, ct)
            ?? throw new KeyNotFoundException("O cliente informado não foi encontrado.");

        var veiculo = await veiculos.GetByIdAsync(veiculoId, ct)
            ?? throw new KeyNotFoundException("O veículo informado não foi encontrado.");

        if (veiculo.ClienteId != cliente.Id)
            throw new InvalidOperationException("O veículo não pertence ao cliente informado.");

        var itensServico = new List<(Servico Servico, int Quantidade)>();

        foreach (var item in servicosSolicitados)
        {
            if (item.ServicoId == Guid.Empty)
                throw new ArgumentException("O ID do serviço é obrigatório.");

            var servico = await servicos.GetByIdAsync(item.ServicoId, ct)
                ?? throw new KeyNotFoundException("O serviço informado não foi encontrado.");

            itensServico.Add((servico, item.Quantidade));
        }

        var itensPeca = new List<PecaInsumo>();

        foreach (var pecaId in pecaIds)
        {
            if (pecaId == Guid.Empty)
                throw new ArgumentException("O ID da peça é obrigatório.");

            var peca = await pecas.GetByIdAsync(pecaId, ct)
                ?? throw new KeyNotFoundException("A peça informada não foi encontrada.");

            if (peca.Status != StatusPecaInsumo.Disponivel)
                throw new InvalidOperationException("A peça não está disponível para inclusão na Ordem de Serviço.");

            itensPeca.Add(peca);
        }

        var os = OrdemServico.Abrir(clienteId, veiculoId, itensServico, itensPeca);

        await ordens.CreateAsync(os, ct);

        return os.Id;
    }
}