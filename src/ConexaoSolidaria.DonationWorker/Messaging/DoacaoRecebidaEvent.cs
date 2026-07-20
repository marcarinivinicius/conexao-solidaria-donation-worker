namespace ConexaoSolidaria.DonationWorker.Messaging;

// Espelha ConexaoSolidaria.CampaignApi.Application.IntegrationEvents.DoacaoRecebidaEvent -
// e o contrato do evento entre os dois servicos, duplicado de proposito (cada
// servico e deployavel/versionado separadamente, nao faz sentido acoplar via
// um pacote compartilhado so por causa de um DTO de mensageria).
public record DoacaoRecebidaEvent(
    Guid DoacaoId,
    Guid CampanhaId,
    Guid DoadorId,
    decimal Valor,
    DateTime RecebidaEm);
