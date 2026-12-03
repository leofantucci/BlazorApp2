# Atualização automática do painel de vendas comerciais

## O que foi alterado

- O painel `/painel-de-controle` e `/vendas-comerciais/visualizar` consulta novamente o PostgreSQL automaticamente a cada 5 segundos.
- Quando o webhook do Asaas confirma o PIX e grava `VendaComercial.Status = Pago`, o painel da Gestão reflete o novo status e os contadores sem precisar atualizar a página.
- Há botão **Atualizar agora** e indicação do horário da última consulta.
- Foram adicionados cards para todos os status existentes no domínio: Aguardando pagamento, Pago, Em produção, Pronto, Enviado, Recebido e Cancelado.
- O painel continua lendo a mesma tabela e usando os mesmos enums/relacionamentos; não foi criada migration nem alterado o modelo do banco.

## Como funciona

A loja Placas Infinity recebe o evento do Asaas em `POST /webhooks/asaas`. O `AsaasWebhookService` valida o token, consulta a cobrança na API do Asaas e persiste o pagamento aprovado e a mudança do pedido no PostgreSQL compartilhado. A Gestão consulta esse mesmo banco a cada 5 segundos e redesenha a tela com os dados atuais.

O polling foi escolhido porque Gestão e Placas Infinity são aplicações separadas. Um evento SignalR local à aplicação da loja não atualizaria, por si só, a sessão aberta em outro serviço Render.

## Configuração necessária para produção

1. Publique a versão atualizada do serviço **Gestão Infinity**, usando o Dockerfile administrativo original (`Dockerfile`). A alteração visual/consulta automática está no projeto `BlazorApp2`; publicar apenas `PlacasInfinity.Web` não atualiza a tela da Gestão.
2. Mantenha Gestão e Placas Infinity apontando para a mesma base PostgreSQL/Neon (`DATABASE_URL`).
3. No serviço Render da loja, configure `Asaas__ApiKey`, `Asaas__BaseUrl` e `Asaas__WebhookToken` para o ambiente correto (Sandbox ou Produção).
4. No painel Asaas do mesmo ambiente, configure o webhook para `https://SEU-DOMINIO-PLACAS/webhooks/asaas`, com o mesmo segredo de `Asaas__WebhookToken` no campo de autenticação/token.
5. Habilite pelo menos `PAYMENT_CONFIRMED` e `PAYMENT_RECEIVED`. Também são tratados `PAYMENT_DELETED`, `PAYMENT_REFUNDED` e `PAYMENT_PARTIALLY_REFUNDED`.
6. Faça um pagamento de teste e confira: evento entregue com sucesso no Asaas; pagamento `Aprovado` na tabela de pagamentos; venda `Pago` no banco; card e linha do pedido atualizados no painel em até aproximadamente 5 segundos após o commit do webhook.

O token do webhook não é a API Key. Não coloque nenhuma das credenciais no código-fonte ou no Git.

## Limitação da validação deste pacote

A revisão foi feita sobre os arquivos do projeto e o fluxo existente do webhook. O ambiente de preparação não possui o SDK `dotnet`, portanto não foi possível executar `dotnet restore`, `dotnet build` ou `dotnet test` aqui. Execute esses comandos localmente antes do deploy:

```bash
dotnet restore BlazorApp2.sln
dotnet build BlazorApp2.sln -c Release
dotnet test BlazorApp2.sln -c Release
```
