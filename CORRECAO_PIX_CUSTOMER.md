# Correção do fluxo PIX — Placas Infinity

## O que foi identificado

O checkout reutilizava `Cliente.AsaasCustomerId` sempre que o campo estava preenchido, sem confirmar se o identificador existia no ambiente Asaas configurado. IDs de clientes do Sandbox não são válidos em Produção (e vice-versa). Isso pode causar a resposta `Customer inválido ou não informado` ao criar a cobrança.

Também havia um segundo cenário: quando uma tentativa local guardava um `TransacaoExternaId` que não existe no ambiente atualmente configurado, a consulta retornava HTTP 404 e interrompia a recuperação do PIX.

## O que foi alterado

- Antes de reutilizar o `AsaasCustomerId`, a aplicação consulta `GET /customers/{id}`.
- O vínculo só é mantido se o Asaas retornar o cliente e o CPF/CNPJ corresponder ao documento salvo localmente.
- Se o cliente não existir naquele ambiente ou o documento não corresponder, a aplicação descarta somente o ID remoto antigo e cria um novo cliente com os dados locais existentes.
- Uma cobrança cujo ID retorna HTTP 404 no ambiente configurado é marcada como tentativa cancelada localmente; o pedido recebe uma nova tentativa, sem apagar o histórico.
- Os erros diferentes de HTTP 404 continuam interrompendo o fluxo. Assim, falhas de autenticação, rede ou indisponibilidade não são tratadas como se o cliente/cobrança não existisse.

Nenhuma migration é necessária para essas alterações.

## Arquivos alterados

- `PlacasInfinity.Web/Services/Payments/AsaasService.cs`
- `PlacasInfinity.Web/Services/LojaService.cs`

## Antes de publicar

1. Faça backup/branch do banco Neon.
2. No ambiente Render da loja, confirme que `Asaas__ApiKey` e `Asaas__BaseUrl` pertencem ao mesmo ambiente. Para Produção:
   - `Asaas__BaseUrl=https://api.asaas.com/v3/`
   - `Asaas__ApiKey` deve ser a chave de Produção.
3. Mantenha `Asaas__WebhookToken` configurado e igual ao Auth Token do webhook.
4. Publique o código atualizado.
5. Execute uma compra controlada de baixo valor e confirme no painel Asaas que o cliente e a cobrança foram criados.
6. Confirme que o QR Code aparece e que o webhook altera o pedido após o pagamento.

## Testes

A revisão foi estática. O ambiente usado para preparar este pacote não possui o SDK `dotnet`, então não foi possível executar `dotnet build` nem `dotnet test`. Antes do deploy, execute na raiz da solução:

```bash
dotnet restore BlazorApp2.sln
dotnet build BlazorApp2.sln -c Release
dotnet test BlazorApp2.sln -c Release
```

Não envie chaves Asaas, `DATABASE_URL`, `.env` ou tokens para o Git nem em mensagens.
