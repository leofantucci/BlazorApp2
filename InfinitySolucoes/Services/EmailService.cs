public async Task EnviarServicoPersonalizadoAsync(
    string nome, string contato, string descricao)
{
    var destino = _config["Resend:EmailDestino"]
                  ?? throw new InvalidOperationException("Resend:EmailDestino não configurado.");
    var remetente = _config["Resend:EmailRemetente"]
                    ?? throw new InvalidOperationException("Resend:EmailRemetente não configurado.");

    var corpoHtml = $@"
        <h2>Novo interesse - Serviços Personalizados</h2>
        <p><strong>Nome:</strong> {System.Net.WebUtility.HtmlEncode(nome)}</p>
        <p><strong>Contato:</strong> {System.Net.WebUtility.HtmlEncode(contato)}</p>
        <hr />
        <p><strong>Descrição do projeto:</strong></p>
        <p>{System.Net.WebUtility.HtmlEncode(descricao).Replace("\n", "<br/>")}</p>";

    var mensagem = new EmailMessage
    {
        From = remetente,
        Subject = "Novo interesse - Serviços Personalizados",
        HtmlBody = corpoHtml
    };
    mensagem.To.Add(destino);

    await _resend.EmailSendAsync(mensagem);

    _logger.LogInformation("E-mail de serviços personalizados enviado para {Destino}", destino);
}