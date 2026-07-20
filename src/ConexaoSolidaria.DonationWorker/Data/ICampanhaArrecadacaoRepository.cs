namespace ConexaoSolidaria.DonationWorker.Data;

public interface ICampanhaArrecadacaoRepository
{
    // Retorna false se a campanha nao existir - o consumer decide o que fazer
    // (nack sem requeue, por exemplo, ja que reprocessar nao vai resolver).
    Task<bool> SomarValorArrecadadoAsync(Guid campanhaId, decimal valor, CancellationToken cancellationToken);
}
