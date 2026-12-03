# Relatório técnico — atualização da Placas Infinity

## Escopo e preservação

As alterações foram feitas sobre a solução existente `BlazorApp2.sln`. Foram preservados os projetos, a arquitetura em camadas, o PostgreSQL compartilhado, as entidades comerciais existentes e a integração entre Gestão Infinity e Placas Infinity. Não foi criada uma estrutura paralela de clientes, vendas ou pagamentos.

## Arquivos alterados

- `PlacasInfinity.Web/Services/Payments/AsaasService.cs` — consulta individual de cobrança e pesquisa por referência externa para reconciliação após timeout.
- `PlacasInfinity.Web/Services/Payments/AsaasWebhookService.cs` — validação do evento por consulta ao Asaas, confirmação em `PAYMENT_CONFIRMED` e `PAYMENT_RECEIVED`, idempotência persistida e histórico de cancelamento/estorno.
- `PlacasInfinity.Web/Services/LojaService.cs` — bloqueio transacional PostgreSQL por venda, consulta do status remoto, reutilização de cobrança pendente, reconciliação de cobrança criada antes de falha HTTP, preservação das tentativas anteriores e persistência do ID remoto antes de recuperar o QR Code.
- `Repositorio/DatabaseEnvironment.cs` — leitura de todas as variáveis definidas no `.env` local, preservando a precedência de variáveis já definidas pelo ambiente.
- `PlacasInfinity.Web/Services/ContaService.cs` — carregamento de pagamentos e histórico junto aos pedidos do cliente.
- `PlacasInfinity.Web/Services/CarrinhoState.cs` — inclusão de quantidade ao adicionar itens para suportar recompra.
- `PlacasInfinity.Web/Components/Pages/MeusPedidos.razor` — filtros, ordenação, links para detalhes e recuperação de pagamentos.
- `PlacasInfinity.Web/Components/Pages/PedidoConfirmado.razor` — detalhes da compra, itens, endereço, histórico de status e pagamentos, verificação/recuperação de PIX e recompra de pedido entregue; valida também a propriedade quando há sessão autenticada.
- `PlacasInfinity.Web/Components/Pages/Comprar.razor` — persistência temporária dos campos do checkout durante refresh e fluxo de login/cadastro.
- `PlacasInfinity.Web/wwwroot/js/placas-cart.js` — armazenamento temporário do rascunho do checkout em `sessionStorage`.
- `PlacasInfinity.Web/wwwroot/app.css` — estilos responsivos para filtros, ações e detalhes dos pedidos.
- `.env.example` — variáveis de ambiente do Asaas.

## Comportamentos implementados

### Pagamentos PIX

- A cobrança pendente é consultada no Asaas antes de ser reutilizada.
- Cobranças `CONFIRMED` ou `RECEIVED` atualizam pagamento e venda para confirmados.
- Cobranças `OVERDUE` ou `DELETED` podem ser substituídas por uma nova tentativa vinculada à mesma venda. Quando a validade do QR expirou, a cobrança pendente é cancelada no Asaas e o cancelamento é confirmado por nova consulta antes da substituição.
- Uma nova tentativa cria outro registro `Pagamento`, preservando a tentativa anterior.
- O QR Code e o payload PIX são validados antes de persistir.
- O identificador da cobrança é persistido antes da chamada do endpoint do QR Code, evitando uma nova cobrança apenas porque a recuperação da imagem falhou.
- Antes de criar outra cobrança, o serviço pesquisa cobranças Asaas pela `externalReference` para reconciliar uma criação que possa ter ocorrido antes de um timeout.
- Um advisory lock transacional do PostgreSQL serializa as tentativas simultâneas por venda entre instâncias da aplicação.

### Webhook

- Mantida a validação de `asaas-access-token` com comparação em tempo constante.
- O evento é consultado no Asaas e os dados de referência externa, valor e status são comparados antes de alterar o banco.
- O índice único existente de `EventoExternoId` continua sendo a proteção final contra processamento duplicado.
- A confirmação não depende de aguardar um segundo evento quando o Asaas já informa `CONFIRMED`.

### Pedidos e checkout

- Meus Pedidos agora permite filtrar e ordenar as compras.
- A página individual apresenta resumo financeiro, itens, endereço, histórico de movimentações e tentativas de pagamento.
- Pedidos de contas autenticadas são conferidos contra o `ClienteId` da conta no backend. Para pedidos de checkout sem conta, permanece o acesso por chave assinada já utilizada no fluxo original.
- Os campos preenchidos no checkout são mantidos em `sessionStorage` durante refresh e retorno do login/cadastro. O carrinho continua usando o armazenamento original.
- Pedidos entregues podem ser adicionados novamente ao carrinho.

## Banco de dados e migrations

Nenhuma nova coluna ou tabela foi necessária para estas alterações. A estrutura atual de `VendaComercial`, `Pagamento`, `ControleComercial` e `AsaasWebhookEventos` foi reaproveitada. A migration existente `20261128010000_AumentarLimiteQrCodePix` continua necessária caso ainda não tenha sido aplicada; ela amplia a coluna do QR Code sem apagar os dados.

Não aplique migrations automaticamente em produção. Faça backup e revise o estado de `__EFMigrationsHistory` antes de atualizar.

## Configuração

Configure no ambiente de execução:

- `DATABASE_URL` — conexão PostgreSQL compartilhada.
- `ASAAS__APIKEY` — chave API do ambiente selecionado.
- `ASAAS__BASEURL` — `https://api-sandbox.asaas.com/v3/` para Sandbox ou `https://api.asaas.com/v3/` para produção.
- `ASAAS__WEBHOOKTOKEN` — segredo aleatório longo, igual ao token configurado no webhook Asaas.

O carregador local `.env` agora disponibiliza também as variáveis Asaas ao processo; variáveis já definidas no ambiente têm precedência. No Render, cadastre os valores diretamente nas Environment Variables.

No Asaas, configure o webhook para `https://SEU_DOMINIO/webhooks/asaas` e envie o segredo no cabeçalho `asaas-access-token`. Use a chave API e o token do mesmo ambiente. Não grave credenciais reais no repositório.

## Execução e validação

Na pasta que contém `BlazorApp2.sln`:

```bash
dotnet restore BlazorApp2.sln
dotnet build BlazorApp2.sln -c Release
dotnet test BlazorApp2.sln -c Release
```

Para revisar/aplicar migrations de forma controlada:

```bash
dotnet ef migrations list --project Repositorio --startup-project PlacasInfinity.Web
dotnet ef database update --project Repositorio --startup-project PlacasInfinity.Web
```

Execute o projeto público com `dotnet run --project PlacasInfinity.Web` e o Gestão Infinity com o projeto `BlazorApp2`, cada um usando o mesmo `DATABASE_URL`. O teste real de pagamento exige credenciais e webhook do Asaas Sandbox.

## Limitações e itens que exigem validação externa

- **Build e testes automatizados não foram executados neste ambiente:** o SDK `dotnet` não está instalado. Portanto, não declaro compilação ou testes aprovados. Execute os comandos acima em ambiente .NET 10 antes do deploy.
- **Asaas Sandbox não foi chamado:** é necessário configurar chave, token e webhook e testar uma cobrança real de Sandbox.
- **Estoque:** o modelo atual `ProdutoComercial` não define uma quantidade vendável nem uma regra de reserva/baixa para a loja. Há estoque e movimentações no domínio de produção, mas não existe neste fluxo uma regra que relacione cada produto comercial e sua composição ao consumo de estoque. Por segurança, não inventei uma baixa automática que poderia consumir matéria-prima/itens incorretos. Essa integração precisa de uma regra de negócio confirmada para cada produto comercial.
- **Rastreamento:** não foi encontrado campo/serviço existente de código de rastreio na entidade de venda comercial; não foi criada uma informação fictícia.
- **E-mail/notificações:** não foi encontrada integração de e-mail pronta no projeto Placas Infinity. Não foram adicionadas credenciais ou provedores fictícios.
- **Estorno parcial:** o enum atual `StatusPagamento` não representa estorno parcial. O evento é registrado no histórico e o status do provedor é preservado, mas o estado financeiro parcial requer modelagem própria antes de conciliação contábil.
- **Concorrência e falha de rede:** o advisory lock e a reconciliação por referência reduzem o risco de cobrança duplicada. Ainda assim, a operação externa e o PostgreSQL não compartilham uma transação distribuída; valide os cenários de timeout e reconciliação no Sandbox antes da produção.

## Checklist antes de produção

- [ ] Executar restore, build Release e testes Release em .NET 10.
- [ ] Fazer backup do PostgreSQL e revisar/aplicar migrations pendentes.
- [ ] Configurar chave e URL de produção do Asaas.
- [ ] Configurar token de webhook idêntico no Asaas e no Render.
- [ ] Testar criação, recuperação, expiração, cancelamento e confirmação de PIX no Sandbox.
- [ ] Testar webhook repetido e indisponibilidade temporária do Asaas.
- [ ] Definir formalmente a regra de estoque para cada ProdutoComercial.
- [ ] Definir serviço de rastreamento e notificações, se desejados.
- [ ] Validar pedidos e pagamentos no Gestão Infinity após os testes de loja.
