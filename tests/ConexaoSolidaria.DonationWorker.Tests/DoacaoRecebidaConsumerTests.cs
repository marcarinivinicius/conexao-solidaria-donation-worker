using System.Text;
using System.Text.Json;
using ConexaoSolidaria.DonationWorker.Consumers;
using ConexaoSolidaria.DonationWorker.Data;
using ConexaoSolidaria.DonationWorker.Messaging;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace ConexaoSolidaria.DonationWorker.Tests;

public class DoacaoRecebidaConsumerTests
{
    private readonly ICampanhaArrecadacaoRepository _repository = Substitute.For<ICampanhaArrecadacaoRepository>();
    private readonly DoacaoRecebidaConsumer _consumer;

    public DoacaoRecebidaConsumerTests()
    {
        _consumer = new DoacaoRecebidaConsumer(_repository, Substitute.For<ILogger<DoacaoRecebidaConsumer>>());
    }

    [Fact]
    public async Task Handle_ComEventoValido_DeveSomarValorNaCampanhaERetornarSucesso()
    {
        var evento = new DoacaoRecebidaEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 150m, DateTime.UtcNow);
        _repository.SomarValorArrecadadoAsync(evento.DoacaoId, evento.CampanhaId, evento.DoadorId, evento.Valor, evento.RecebidaEm, Arg.Any<CancellationToken>())
            .Returns((CampanhaEncontrada: true, JaProcessada: false));

        var resultado = await _consumer.Handle(1, false, null!, ToBody(evento), CancellationToken.None);

        Assert.True(resultado.IsSucceeded);
        await _repository.Received(1).SomarValorArrecadadoAsync(evento.DoacaoId, evento.CampanhaId, evento.DoadorId, evento.Valor, evento.RecebidaEm, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_QuandoCampanhaNaoExiste_DeveRetornarSucessoMesmoAssim()
    {
        var evento = new DoacaoRecebidaEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 150m, DateTime.UtcNow);
        _repository.SomarValorArrecadadoAsync(evento.DoacaoId, evento.CampanhaId, evento.DoadorId, evento.Valor, evento.RecebidaEm, Arg.Any<CancellationToken>())
            .Returns((CampanhaEncontrada: false, JaProcessada: false));

        var resultado = await _consumer.Handle(1, false, null!, ToBody(evento), CancellationToken.None);

        // Sucesso (ack) mesmo sem achar a campanha - reprocessar nao resolveria.
        Assert.True(resultado.IsSucceeded);
    }

    [Fact]
    public async Task Handle_QuandoDoacaoJaProcessada_DeveIgnorarSemErro()
    {
        var evento = new DoacaoRecebidaEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 150m, DateTime.UtcNow);
        _repository.SomarValorArrecadadoAsync(evento.DoacaoId, evento.CampanhaId, evento.DoadorId, evento.Valor, evento.RecebidaEm, Arg.Any<CancellationToken>())
            .Returns((CampanhaEncontrada: true, JaProcessada: true));

        var resultado = await _consumer.Handle(1, redelivered: true, null!, ToBody(evento), CancellationToken.None);

        // Redelivery do RabbitMQ da mesma doacao - idempotente, sucesso sem duplicar.
        Assert.True(resultado.IsSucceeded);
    }

    [Fact]
    public async Task Handle_ComMensagemMalformada_DeveRetornarSucessoSemChamarRepositorio()
    {
        var resultado = await _consumer.Handle(1, false, null!, Encoding.UTF8.GetBytes("nao-e-json"), CancellationToken.None);

        Assert.True(resultado.IsSucceeded);
        await _repository.DidNotReceive().SomarValorArrecadadoAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ComValorZeroOuNegativo_DeveDescartarSemChamarRepositorio()
    {
        var evento = new DoacaoRecebidaEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 0m, DateTime.UtcNow);

        var resultado = await _consumer.Handle(1, false, null!, ToBody(evento), CancellationToken.None);

        Assert.True(resultado.IsSucceeded);
        await _repository.DidNotReceive().SomarValorArrecadadoAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    private static byte[] ToBody(DoacaoRecebidaEvent evento) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evento));
}
