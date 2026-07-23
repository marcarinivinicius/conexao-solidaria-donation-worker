namespace ConexaoSolidaria.DonationWorker.Data;

public interface ICampanhaArrecadacaoRepository
{
    // Idempotente: DoacaoId ja processado (redelivery do RabbitMQ) nao soma
    // de novo - JaProcessada=true nesse caso. CampanhaEncontrada so importa
    // quando JaProcessada=false (primeira vez processando essa doacao).
    Task<(bool CampanhaEncontrada, bool JaProcessada)> SomarValorArrecadadoAsync(
        Guid doacaoId, Guid campanhaId, Guid doadorId, decimal valor, DateTime recebidaEm, CancellationToken cancellationToken);
}
