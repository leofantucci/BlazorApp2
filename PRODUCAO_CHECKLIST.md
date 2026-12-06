# Preparação para produção — Placas Infinity

## Estado deste pacote

Esta revisão implementa:
- checkout bloqueado para visitantes: o cliente pode navegar e montar o carrinho sem conta, mas precisa entrar ou se cadastrar para criar o pedido;
- preservação do carrinho no navegador durante o redirecionamento para cadastro/login;
- prioridade aos dados já salvos na conta, restaurando do rascunho apenas os campos que ainda estiverem vazios;
- persistência de endereço, cidade, UF e CEP no cadastro do cliente após a compra;
- bloqueio também no serviço de domínio para impedir criação de pedidos sem um `UsuarioComercial` autenticado;
- validação antifalsificação (CSRF) nos endpoints POST manuais de cadastro, login, logout e atualização de perfil;
- validação dos hosts HTTPS oficiais do Asaas e do caminho `/v3`, além do limite mínimo de cobrança configurado no código.

**Este pacote ainda não pode ser declarado certificado/pronto para receber pagamentos reais.** O ambiente de geração não possui o SDK `dotnet`; portanto, não foi possível executar `dotnet restore`, `dotnet build` ou `dotnet test`. A validação final precisa ser feita no seu ambiente antes de abrir a loja ao público.

## Antes de qualquer deploy

1. Faça backup do PostgreSQL/Neon.
2. Confirme que o `.env` preenchido não está no Git:
   ```bash
   git status --short
   git check-ignore -v .env
   ```
3. Atualize o SDK .NET 10 e rode:
   ```bash
   dotnet restore BlazorApp2.sln
   dotnet build BlazorApp2.sln -c Release
   dotnet test BlazorApp2.sln -c Release
   ```
4. Se algum teste/build falhar, não publique. Corrija e repita os três comandos.
5. Confira se as migrations existentes estão aplicadas ao banco correto:
   ```bash
   dotnet ef migrations list --project Repositorio --startup-project PlacasInfinity.Web
   ```
   O projeto compartilha banco com o Gestão Infinity. Não rode `database update` sem backup e sem confirmar que está apontando para o banco correto.
6. Revise o SQL gerado antes de aplicar migrations:
   ```bash
   dotnet ef migrations script --project Repositorio --startup-project PlacasInfinity.Web
   ```
   Depois de revisar e confirmar o destino:
   ```bash
   dotnet ef database update --project Repositorio --startup-project PlacasInfinity.Web
   ```
   Se o comando `dotnet ef` não existir:
   ```bash
   dotnet tool install --global dotnet-ef
   ```
   Use a versão compatível com o EF Core usado na solução.

## Configuração do Render

O `appsettings.json` da loja aponta por padrão para Produção; `appsettings.Development.json` mantém Sandbox para desenvolvimento. Configure as variáveis no serviço Web, nunca dentro do código nem no Git:

- `ASPNETCORE_ENVIRONMENT=Production`
- `DATABASE_URL` = connection string PostgreSQL/Neon de produção com SSL obrigatório.
- `Asaas__ApiKey` = chave privada da conta Asaas de PRODUÇÃO.
- `Asaas__BaseUrl=https://api.asaas.com/v3/`
- `Asaas__WebhookToken` = segredo aleatório longo, exclusivo para autenticar o webhook.
- `ASPNETCORE_URLS=http://0.0.0.0:10000` somente se a configuração de porta do serviço Render exigir essa porta; caso contrário mantenha a configuração definida no serviço.

Não reutilize chave Sandbox em Produção. Não publique a chave em logs, commits, prints ou mensagens.

## Configuração do Asaas

1. Finalize a validação cadastral da conta e habilite os meios de recebimento.
2. Gere uma chave de API de Produção no painel Asaas.
3. Cadastre o webhook apontando para `https://SEU-DOMINIO/webhooks/asaas`.
4. Configure o mesmo segredo em `Asaas__WebhookToken` no Render e no cadastro do webhook, no campo de autenticação/token suportado pelo painel.
5. Habilite eventos de pagamento necessários ao fluxo e confirme que o webhook chega ao ambiente de produção.
6. Faça uma cobrança real de valor baixo, pague com uma conta bancária diferente e confirme: webhook, banco, estado do pedido e conciliação no Asaas.
7. Não considere o pedido pago só porque o navegador exibiu uma tela de sucesso. A confirmação precisa vir do Asaas.

## Git — publicar a versão revisada

Faça isso no repositório local depois de extrair o ZIP e revisar as alterações:

```bash
git status
git diff --check
git diff
dotnet restore BlazorApp2.sln
dotnet build BlazorApp2.sln -c Release
dotnet test BlazorApp2.sln -c Release
git add .
git commit -m "Prepare Placas Infinity for production"
git push origin main
```

Se o repositório já tiver alterações suas, não use `git reset --hard`, `git clean -fd` ou force push. Faça backup/commit das alterações antes de substituir arquivos.

## Itens obrigatórios ainda pendentes antes de abrir a loja

- Executar e validar o fluxo completo de cadastro/login + carrinho + checkout em navegador real, incluindo recarregamento e retorno do redirecionamento.
- Implementar recuperação de senha e verificação de e-mail. Sem esses recursos, clientes que perderem acesso à conta precisarão de atendimento manual.
- Adicionar rate limiting também à geração/recuperação de cobranças PIX.
- Integrar cotação de frete por CEP/transportadora se a tarifa não for igual para todos os destinos. Esta versão inclui `Loja:FreteFixo = 15.00` como valor inicial de demonstração no `appsettings.json`; ajuste para sua tarifa real. No Render, prefira definir `Loja__FreteFixo` com o valor correto, pois a variável de ambiente sobrescreve o appsettings.
- Definir política de estoque/reserva e baixa de estoque; a disponibilidade comercial hoje é controlada pelo campo `ProdutoComercial.Disponivel`.
- Rever a persistência de endereços múltiplos; atualmente o checkout salva um endereço principal e cada venda mantém seu próprio snapshot de entrega.
- Auditar transições de status do webhook, estornos e conciliação periódica com o Asaas.
- Validar o comportamento de expiração e reemissão de PIX sem deixar cobrança antiga pagável.
- Publicar Política de Privacidade, Termos de Compra, Entrega, Trocas e Devoluções, com revisão jurídica adequada.
- Confirmar backups automáticos e testar restauração do banco.
- Fazer teste ponta a ponta em produção controlada, incluindo compra, pagamento, webhook, cancelamento, estorno e rastreio.

## Importante sobre banco compartilhado

Gestão Infinity e Placas Infinity utilizam o mesmo PostgreSQL. As migrations pertencem ao projeto `Repositorio` e podem afetar ambos os sistemas. Sempre faça backup, gere/revise o script SQL e aplique migrations em janela controlada. Não crie migrations apenas para "sincronizar" sem conferir o `ModelSnapshot` e o estado real do banco.


## Estoque comercial adicionado nesta revisão

- A Gestão Infinity ganhou a rota `/estoque-comercial`, disponível para `admin` e `gerente`.
- O módulo utiliza as tabelas existentes `Estoque` e `MovimentacoesEstoque`; não exige migration nova.
- Ao abrir a tela, cria apenas saldos zerados ausentes para produtos comerciais já cadastrados, sem alterar saldos existentes.
- Registra entradas/saídas, impede saída maior que o saldo e mantém histórico de até 100 movimentações recentes na tela.
- Cadastre o saldo inicial de cada produto antes de vender. **Atenção:** esta entrega é controle manual; ainda não há reserva/baixa automática no checkout/pagamento. Não trate o saldo como bloqueio de venda online até implementar e homologar a reserva de estoque.

## Health checks

- `/health`: liveness simples para Cron Job/monitoramento de processo.
- `/health/ready`: readiness que testa conexão com PostgreSQL e retorna HTTP 503 se o banco estiver indisponível. Configure o health check path do Render como `/health/ready`. O Cron Job pode continuar chamando `/health` a cada 10 minutos se necessário no plano Free.
