# Guia de publicação — Placas Infinity (Render + NeonDB + Asaas)

Este projeto mantém a estrutura original: Gestão Infinity (`BlazorApp2`) e loja pública (`PlacasInfinity.Web`) são aplicações separadas e compartilham o mesmo PostgreSQL. O domínio `infinity-solucoes.com` permanece na Lovable; a loja pública usa `placas.infinity-solucoes.com`.

> Não publique para clientes reais antes de executar restore/build/test e validar uma compra ponta a ponta. Este pacote foi revisado estaticamente, mas o ambiente em que foi preparado não tinha o SDK `dotnet` para compilar e executar os testes.

## 1. Preparar o NeonDB

1. Entre no projeto Neon que já é usado pelo Gestão Infinity. Não crie outro banco vazio se a gestão já contém seus produtos/clientes.
2. Abra **Connect** e copie a connection string PostgreSQL. Para a aplicação hospedada, prefira a string com SSL e o endpoint pooler quando disponível; para aplicar migrations, use a connection string direta (sem pooler).
3. Guarde a string em local seguro. Ela contém usuário e senha.
4. Antes de alterar o schema, crie um backup/branch do banco no Neon.
5. Confirme que a connection string aponta para o banco correto. Gestão Infinity e Placas Infinity compartilham o banco e as migrations de `Repositorio` podem afetar os dois.

Exemplo de formato aceito pela aplicação:

```text
Host=SEU_HOST;Port=5432;Database=neondb;Username=SEU_USUARIO;Password=SUA_SENHA;SSL Mode=Require
```

Também é aceita a URI `postgresql://...` fornecida pelo Neon.

## 2. Conferir e aplicar migrations

Na máquina local, instale o SDK .NET 10 compatível com os pacotes do projeto e, se necessário, a ferramenta EF:

```bash
dotnet tool install --global dotnet-ef --version 10.0.12
```

Na raiz da solução, defina temporariamente `DATABASE_URL` com a connection string **direta** do Neon e execute:

```bash
dotnet restore BlazorApp2.sln
dotnet build BlazorApp2.sln -c Release
dotnet test BlazorApp2.sln -c Release
dotnet ef migrations list --project Repositorio --startup-project PlacasInfinity.Web --context MyDBContext
dotnet ef migrations script --project Repositorio --startup-project PlacasInfinity.Web --context MyDBContext -o migration-review.sql
```

Revise `migration-review.sql`. Só depois de confirmar que o destino é o banco correto e que o script não remove dados necessários, aplique:

```bash
dotnet ef database update --project Repositorio --startup-project PlacasInfinity.Web --context MyDBContext
```

Não rode `database update` em um banco de produção sem backup e sem revisar o SQL. Não é necessária uma migration nova apenas para as alterações de checkout desta revisão: elas usam colunas já existentes em `Cliente`.

## 3. Configurar o serviço da loja no Render

Crie/edite um serviço **Web Service** conectado ao repositório GitHub:

- **Root Directory:** deixe vazio (raiz do repositório).
- **Runtime:** Docker.
- **Dockerfile Path:** `Dockerfile.PlacasInfinity.Web`.
- **Branch:** `main` (ou a branch que você realmente publica).
- **Auto-Deploy:** conforme seu fluxo de publicação.
- **Health Check Path:** `/health/ready`. O endpoint `/health` é liveness simples e `/health/ready` confirma também a conexão com PostgreSQL.

O Dockerfile publica `PlacasInfinity.Web` e respeita a variável `PORT` fornecida pelo Render. Não configure o serviço para iniciar o projeto administrativo `BlazorApp2`.

Em **Environment**, crie estas variáveis:

| Chave | Valor |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `DATABASE_URL` | Connection string do Neon com SSL; use o endpoint pooler recomendado para a aplicação |
| `Asaas__ApiKey` | Chave da API correspondente ao ambiente Asaas escolhido |
| `Asaas__BaseUrl` | `https://api-sandbox.asaas.com/v3/` para testes ou `https://api.asaas.com/v3/` para produção |
| `Asaas__WebhookToken` | Segredo aleatório longo, exclusivo para autenticar o webhook |
| `LOJA__FRETEFIXO` | Frete fixo em reais (ex.: `18.90`); use `0` somente se houver frete grátis para todos os destinos |

Não coloque aspas em torno dos valores no painel do Render. Não crie `appsettings.Production.json` com credenciais e nunca faça commit de `.env`.

A aplicação usa cookies seguros em Production. O domínio público deve estar em HTTPS.

**Atenção ao frete:** o projeto ainda não tem cotação automática por CEP/transportadora. O checkout agora fica bloqueado até configurar `LOJA__FRETEFIXO`, evitando criar pedidos com frete zero por acidente. Esse valor é uma tarifa fixa para todos os destinos; só use se essa for realmente sua política comercial. Se o frete variar por CEP, integre uma API de frete antes de vender ao público.

## 4. Configurar o serviço da Gestão Infinity no Render

A Gestão e a loja são dois serviços independentes. Para publicar/atualizar a Gestão:

- **Root Directory:** raiz do repositório (campo vazio).
- **Runtime:** Docker.
- **Dockerfile Path:** `Dockerfile`.
- **Health Check Path:** `/health` (ou o endpoint equivalente que já esteja implementado na versão da Gestão).
- Configure `DATABASE_URL` com a mesma base Neon, `ASPNETCORE_ENVIRONMENT=Production` e as demais variáveis já utilizadas pela Gestão.

Não use `Dockerfile.PlacasInfinity.Web` no serviço administrativo. Para a loja, use exclusivamente esse Dockerfile.

## 5. Configurar domínio no Render

1. No serviço da loja, abra **Settings → Custom Domains**.
2. Adicione `placas.infinity-solucoes.com`.
3. Copie exatamente o destino DNS indicado pelo Render.
4. No provedor DNS do domínio, crie/ajuste o CNAME de `placas` para o destino indicado pelo Render.
5. Não altere o domínio raiz `infinity-solucoes.com`, que continua apontando para a Lovable.
6. Aguarde a validação DNS e o certificado TLS do Render.
7. Teste `https://placas.infinity-solucoes.com` em janela anônima.

Não invente o destino CNAME: use o valor exibido no painel do Render para esse serviço.

## 6. Configurar o Asaas — primeiro Sandbox

1. Entre no painel Asaas e selecione o ambiente Sandbox.
2. Gere uma chave de API Sandbox.
3. No Render, configure `Asaas__ApiKey` com essa chave e `Asaas__BaseUrl` com `https://api-sandbox.asaas.com/v3/`.
4. Gere um segredo longo e aleatório (mínimo de 32 caracteres, sem espaços) para o webhook. Configure o mesmo valor em `Asaas__WebhookToken` no Render e no campo Auth Token do webhook no Asaas. Esse token é diferente da API Key.
5. Cadastre o webhook para:

```text
https://placas.infinity-solucoes.com/webhooks/asaas
```

6. Habilite os eventos de pagamento usados pelo fluxo: `PAYMENT_CONFIRMED`, `PAYMENT_RECEIVED`, `PAYMENT_DELETED`, `PAYMENT_REFUNDED` e `PAYMENT_PARTIALLY_REFUNDED`.
7. Faça pedidos de teste com CPFs/CNPJs de teste aceitos pelo Sandbox. Confirme que o QR Code aparece, que o pagamento de teste é processado e que o webhook atualiza o pedido.
8. Teste também webhook duplicado, cobrança expirada, nova tentativa, cancelamento e falha temporária de comunicação.

A chave e a URL precisam ser do mesmo ambiente. Nunca use chave Sandbox com URL de produção nem o contrário. O endpoint `/dev/asaas-status` só existe em Development e não deve ser usado em produção.

## 7. Virar para Produção no Asaas

Só depois dos testes Sandbox:

1. Conclua a validação cadastral da conta Asaas e habilite recebimentos.
2. Gere uma chave de API de **Produção**.
3. Troque no Render `Asaas__ApiKey` pela chave de Produção.
4. Troque `Asaas__BaseUrl` para `https://api.asaas.com/v3/`.
5. Confirme que o webhook de produção está cadastrado no ambiente correto, com o mesmo `Asaas__WebhookToken`.
6. Faça uma compra real controlada de baixo valor e pague com outra conta bancária. Confirme a cobrança no painel Asaas, o recebimento do webhook e a mudança de status no pedido.

Não confunda a criação da cobrança com o pagamento: o pedido só deve ser considerado pago após confirmação processada e validada pelo Asaas.

## 8. Publicar e validar o fluxo do cliente

Depois do deploy, teste em janela anônima e também com uma conta já cadastrada:

1. Abrir a loja sem login.
2. Adicionar dois ou mais produtos, alterar quantidades e atualizar a página; o carrinho deve continuar lá.
3. Ir para finalizar compra sem login; o sistema deve exigir cadastro/login e manter o carrinho.
4. Criar uma conta; deve retornar ao checkout.
5. Preencher CPF/CNPJ e endereço, finalizar e confirmar a criação do pedido.
6. Conferir o QR Code PIX e pagar no Sandbox.
7. Abrir **Meus pedidos** e conferir o status.
8. Sair, entrar novamente e conferir o preenchimento automático de nome, e-mail, documento e endereço.
9. Tentar acessar o pedido de outra conta; os pedidos não podem vazar entre clientes.
10. Conferir o pedido no Gestão Infinity e verificar se os dados do cliente e a venda estão corretos.

## 9. Antes de divulgar a loja

Ainda precisam de validação/decisão operacional antes de considerar a loja pronta para uma operação pública contínua:

- recuperação de senha e verificação de e-mail;
- limitação de tentativas de login/cadastro e proteção contra abuso;
- política de privacidade, termos de compra, entrega, trocas e devoluções;
- cotação de frete por CEP/transportadora e cálculo de prazo (o valor fixo é apenas uma configuração provisória);
- política de reserva/baixa automática de estoque: o novo módulo comercial faz controle manual de saldo, mas ainda não reserva unidades no checkout nem baixa automaticamente após pagamento;
- procedimento de atendimento para PIX expirado, pagamento duplicado, estorno e chargeback;
- backup automático e teste de restauração do Neon;
- monitoramento de erros/logs e alertas de indisponibilidade;
- testes de carga e de reconexão do Blazor Server.

O serviço Render Free pode dormir após inatividade e causar demora no primeiro acesso. Para uma loja comercial, avalie um plano sem suspensão e monitore a disponibilidade. Não habilite múltiplas instâncias sem planejar afinidade de sessão, Data Protection compartilhada e escalabilidade do estado do Blazor Server.


## 10. Estoque comercial na Gestão Infinity

1. Entre na Gestão Infinity com perfil `admin` ou `gerente`.
2. Abra o menu de vendas/e-commerce e selecione **Estoque Comercial**.
3. Para cada produto comercial, registre uma **Entrada** correspondente ao saldo físico inicial. A tela cria saldo zero apenas para os produtos que ainda não possuem registro.
4. Use **Saída** para ajustes/perdas; o sistema bloqueia saídas maiores que o saldo.
5. Consulte o histórico na mesma tela. A lista de Produtos da Loja também exibe o saldo.

Importante: o saldo manual não é ainda uma reserva transacional para compras simultâneas. Até implementar e testar reserva/baixa automática, acompanhe o estoque manualmente e não anuncie disponibilidade automática baseada nesse saldo.


### Fotos dos produtos entre Gestão Infinity e Placas Infinity

Os dois serviços precisam apontar para o mesmo armazenamento de fotos. Como discos persistentes do Render não são compartilhados entre serviços independentes, a configuração recomendada para esta versão é a loja buscar as imagens pelo endereço público do serviço Gestão Infinity.

- **Gestão Infinity:** configure `PRODUCT_IMAGES_PATH` para um diretório dentro do disco persistente montado no serviço (por exemplo, `/var/data/uploads/produtos`). O diretório deve ser o mesmo usado pelo upload de fotos.
- **PlacasInfinity.Web:** configure `PRODUCT_IMAGES_BASE_URL` com a URL pública HTTPS do serviço Gestão Infinity, sem barra no final (por exemplo, `https://gestao-seu-servico.onrender.com`).
- Se a loja também tiver um diretório local persistente com as mesmas imagens, pode configurar `PRODUCT_IMAGES_PATH` nela; esse arquivo local tem prioridade sobre a busca remota.
- Não configure `PRODUCT_IMAGES_BASE_URL` com URL de visitante ou domínio da própria loja: deve ser a URL base pública do serviço que serve `/uploads/produtos/`.

A loja expõe as fotos em seu próprio domínio por `/uploads/produtos/{arquivo}.webp`, validando o nome, o MIME e a assinatura WEBP antes de responder. Assim, o navegador não precisa acessar um domínio externo e a CSP continua restrita a `default-src 'self'`. O JavaScript de fallback também é carregado como arquivo local, sem `onerror` inline.

**Atenção:** sem `PRODUCT_IMAGES_BASE_URL` na loja (ou sem um `PRODUCT_IMAGES_PATH` local contendo as mesmas imagens), fotos já enviadas no painel não poderão ser recuperadas pela loja. A imagem padrão `placaAproxime.webp` será exibida no lugar.
