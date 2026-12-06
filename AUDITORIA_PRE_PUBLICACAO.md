# Auditoria pré-publicação — Placas Infinity

**Versão analisada:** `BlazorApp2_Craft_Cards_Escuros_Corrigido.zip`  
**Data da revisão:** 04/12/2026  
**Aplicação:** .NET 10, Blazor Server, EF Core, PostgreSQL/NeonDB, Render e Asaas PIX  
**URL informada:** https://placas-infinity.onrender.com

## 1. Escopo e limitações

A revisão foi feita sobre o código-fonte contido no ZIP. O arquivo original foi preservado separadamente antes das alterações. O ZIP não contém a pasta `.git`, portanto não foi possível auditar o histórico de commits nem confirmar se algum segredo já foi publicado anteriormente.

O ambiente desta execução não possui o executável `dotnet`. Por isso, `dotnet restore`, `dotnet build` e `dotnet test` **não foram executados**. Nenhum resultado de compilação ou teste é declarado neste relatório. Também não foram executados testes reais contra Render, NeonDB ou Asaas, nem medições PageSpeed.

A política de privacidade adicionada é uma minuta operacional e **não constitui validação jurídica**.

## 2. Alterações efetivamente realizadas

### Segurança e autorização
- Adicionado `[Authorize]` às nove páginas internas do ERP que não possuíam atributo explícito: Embalagens, Vendas, Produtos, Matérias-primas, Produtos comerciais, Fornecedores, Vendas comerciais, Impressoras e Clientes.
- Mantido o processamento de autorização por componente no Blazor; o endpoint raiz do Razor Components continua permitindo o roteamento, enquanto as páginas internas exigem autorização explícita.
- Removida a configuração que limpava `KnownProxies` e `KnownIPNetworks` na loja. A aplicação agora só aceita proxies encaminhados explicitamente cadastrados em `TRUSTED_PROXY_IPS`, com limite de um salto.
- O resolvedor de connection string agora força `SSL Mode=Require` em conexões PostgreSQL de produção que usam formato de palavras-chave e que estejam em `Disable` ou `Prefer`. URLs PostgreSQL já eram convertidas para SSL obrigatório.
- Mensagens de erro da API Asaas não reproduzem descrições livres retornadas pelo provedor, reduzindo o risco de ecoar dados pessoais em telas.
- Adicionado teste unitário para a exigência de TLS no resolvedor de connection string.

### LGPD e transparência
- Criada a rota pública `/privacidade`, com descrição dos dados tratados, finalidades, bases legais possíveis, operadores identificados no código, conservação, direitos e pendências que precisam ser preenchidas pelo controlador.
- Criada a exportação autenticada `GET /privacidade/exportar`.
- A exportação deriva o cliente do `ClaimTypes.NameIdentifier` autenticado; não recebe `ClienteId` ou `UsuarioId` do navegador.
- O JSON inclui cadastro, pedidos, itens e metadados de pagamentos do titular. Não inclui hash de senha, senha, token, identificador remoto do cliente Asaas, QR Code PIX ou payload bruto de webhook.
- Adicionado acesso à área de privacidade em Minha Conta.
- A exportação envia cabeçalhos `no-store` e nome de arquivo datado.

### SEO, erros e rastreabilidade
- Idioma do documento alterado para `pt-BR`.
- Adicionados metadados básicos de descrição, Open Graph e cor de tema.
- Canonical da página inicial e metadados específicos da página inicial.
- Criados `robots.txt` e `sitemap.xml`, sem incluir rotas privadas no sitemap e bloqueando rotas de conta/pedido no robots.
- Melhorada a página 404 em português, com link de retorno à loja.
- A referência a favicon inexistente foi omitida em vez de apontar para um arquivo quebrado.

## 3. Arquivos alterados

- `.env.example`
- `BlazorApp2/Program.cs`
- `BlazorApp2/Components/Pages/Privado/User/Roots/Embalagens.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/Vendas.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/Produtos.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/MateriasPrimas.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/ProdutosComerciais.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/Fornecedores.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/VendasComerciais.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/Impressoras.razor`
- `BlazorApp2/Components/Pages/Privado/User/Roots/Clientes.razor`
- `BlazorApp2.Tests/SegurancaTests.cs`
- `Repositorio/ConnectionStringResolver.cs`
- `PlacasInfinity.Web/Program.cs`
- `PlacasInfinity.Web/Services/ContaService.cs`
- `PlacasInfinity.Web/Services/Payments/AsaasService.cs`
- `PlacasInfinity.Web/Components/App.razor`
- `PlacasInfinity.Web/Components/Pages/Home.razor`
- `PlacasInfinity.Web/Components/Pages/MinhaConta.razor`
- `PlacasInfinity.Web/Components/Pages/NotFound.razor`
- `PlacasInfinity.Web/Components/Pages/Privacidade.razor` (novo)
- `PlacasInfinity.Web/wwwroot/robots.txt` (novo)
- `PlacasInfinity.Web/wwwroot/sitemap.xml` (novo)

Nenhuma migration foi criada, pois as alterações implementadas não adicionam colunas ou tabelas.

## 4. Variáveis de ambiente

| Variável | Finalidade | Situação |
|---|---|---|
| `DATABASE_URL` | PostgreSQL/NeonDB | Obrigatória |
| `ASPNETCORE_ENVIRONMENT` | Ambiente ASP.NET | Configurar como `Production` no Render |
| `Asaas__ApiKey` | Chave do Asaas | Obrigatória para cobrar |
| `Asaas__BaseUrl` | API Sandbox ou Produção | Deve corresponder à chave |
| `Asaas__WebhookToken` | Autenticação do webhook | Obrigatória; mínimo de 32 caracteres em produção |
| `TRUSTED_PROXY_IPS` | IPs de proxies confiáveis | Configurar somente com IPs confirmados; não usar faixa ampla |
| `Loja__FreteFixo` | Frete fixo da loja | Obrigatória para checkout conforme validação existente |
| `BOOTSTRAP_ADMIN_LOGIN` | Primeiro administrador do ERP | Somente bootstrap controlado |
| `BOOTSTRAP_ADMIN_PASSWORD` | Senha do primeiro administrador | Somente bootstrap controlado |

Não colocar segredos em `appsettings.json`, no Git ou no frontend. A configuração efetiva do Render deve ser conferida diretamente no painel.

## 5. Auditoria por domínio

### Pagamentos e Asaas
**Encontrado no código:** criação de cliente e cobrança PIX, consulta de cobrança, QR Code, cancelamento de cobrança, reconciliação por referência externa, lock transacional PostgreSQL, validação de token do webhook, confirmação do status remoto e idempotência por ID de evento.

**Não concluído:** fluxo de solicitação de arrependimento/reembolso pelo cliente, autorização administrativa do estorno, chamada de estorno pela API, prevenção de estorno duplicado e atualização transacional integral de pedido/pagamento para cada modalidade de reembolso. O webhook já reconhece eventos de estorno integral e parcial, mas isso não equivale a um fluxo completo de reembolso.

**Ação antes de publicar:** executar testes Sandbox de ponta a ponta, incluindo timeout após criação, reenvio de webhook, pagamento confirmado, cobrança excluída, estorno e divergência de valor/referência.

### Assinaturas
Não foi identificado um sistema de assinatura recorrente no código da loja. A documentação operacional deve descrever a operação atual como pagamentos por pedido, não como assinatura.

### Autenticação
Há hash de senha para usuários comerciais, cookies HttpOnly/Secure em produção, antiforgery nos formulários/endpoints observados e rate limit para operações de conta. Ainda precisam ser implementados e testados recuperação de senha, confirmação de e-mail, revogação global de sessões após troca de senha e proteção consistente contra enumeração/credential stuffing. O rate limit por IP também precisa ser validado atrás do proxy real do Render.

### Dados e LGPD
A exportação JSON foi implementada. Solicitação de exclusão, fila administrativa, confirmação de identidade reforçada, anonimização seletiva, política de retenção por categoria, revogação de sessões e confirmação ao titular **não foram implementadas**. Não apagar registros financeiros/fiscais sem análise das obrigações de retenção.

A política depende do preenchimento de razão social, CNPJ, canal de privacidade, prazos reais, bases legais por finalidade, operadores/contratos e locais de tratamento. O texto não deve ser tratado como juridicamente aprovado.

### Crianças e adolescentes
Não foi implementado um procedimento completo de identificação e tratamento de contas de menores, declaração de responsável com verificação proporcional ou fluxo de revisão. Não coletar data de nascimento sem necessidade documentada. A contratação por responsável legal e o melhor interesse exigem desenho operacional e validação jurídica antes da publicação.

### Data Protection
O projeto da loja persiste o key ring no PostgreSQL por meio de `PostgresXmlRepository`, o que ajuda a manter cookies entre reinicializações. **Não foi confirmada proteção criptográfica das chaves em repouso**. Antes da publicação, configurar proteção do key ring com certificado/chave gerenciada e protegida por segredo, validar rotação/backup e testar a leitura das chaves existentes. Não apagar nem substituir a tabela de chaves durante essa configuração.

### PostgreSQL e infraestrutura
O resolvedor força SSL em produção para conexões de formato keyword. Ainda é necessário verificar no painel Neon: política de acesso, usuário com privilégio mínimo, backups, retenção, restauração testada e região/localização do processamento. O código não consegue comprovar essas configurações externas.

### Logs e segredos
A varredura estática do conteúdo do ZIP não encontrou padrões óbvios de chave Asaas, chave privada ou credenciais longas nos arquivos examinados. Isso não substitui auditoria de histórico Git: o ZIP não contém `.git`. Se alguma chave real já foi commitada ou compartilhada, rotacioná-la mesmo que o arquivo atual esteja limpo.

### Avaliações e Google
Não foi identificado sistema próprio de avaliações de clientes ou integração de Google Reviews na loja. Não adicionar depoimentos fictícios nem apresentar conteúdo administrativo como avaliação de cliente.

### Analytics
Não foi identificado GA4 configurado. Nenhum Measurement ID foi inventado. Caso seja instalado, implementar consentimento aplicável e impedir envio de CPF, e-mail, telefone, endereço ou dados de pedido identificáveis.

### UX, imagens e performance
Foram preservadas as páginas e estilos existentes. Não foram executados testes automatizados de viewport, acessibilidade WCAG, Lighthouse ou PageSpeed Insights. Não há resultado medido para LCP, INP ou CLS. A otimização de imagens deve ser feita após inventário de dimensões/peso e validação visual.

## 6. Pendências bloqueadoras antes da publicação

- [ ] Instalar/configurar .NET 10 SDK e executar `dotnet restore`.
- [ ] Executar `dotnet build` e corrigir todos os erros e warnings relevantes.
- [ ] Executar `dotnet test` com banco isolado.
- [ ] Testar autorização real de cada rota ERP e isolamento Cliente A/Cliente B.
- [ ] Implementar e testar o fluxo administrativo de exclusão/anonimização LGPD.
- [ ] Completar Data Protection com criptografia do key ring em repouso e validar persistência após restart/deploy.
- [ ] Confirmar proxy confiável e comportamento de IP/rate limit no Render.
- [ ] Confirmar TLS, backup e restauração do NeonDB.
- [ ] Implementar fluxo completo de arrependimento/reembolso e testar no Asaas Sandbox.
- [ ] Validar CPF/CNPJ e a necessidade do documento em cada cenário de checkout.
- [ ] Definir procedimento para compra por responsável legal e menores.
- [ ] Preencher os dados reais do controlador e canal de privacidade.
- [ ] Obter revisão jurídica da política, termos, CDC e procedimentos LGPD.
- [ ] Verificar domínio canônico definitivo e metadados de páginas de produto.
- [ ] Executar testes mobile/tablet/desktop e PageSpeed.
- [ ] Configurar e testar monitoramento, resposta a incidentes e restauração.

## 7. Checklist de publicação no Render

1. Definir `ASPNETCORE_ENVIRONMENT=Production`.
2. Configurar `DATABASE_URL` com credencial de produção e TLS.
3. Configurar `Asaas__ApiKey`, `Asaas__BaseUrl` e `Asaas__WebhookToken` no ambiente, nunca no repositório.
4. Garantir que chave e URL Asaas pertençam ao mesmo ambiente.
5. Configurar `Loja__FreteFixo` com o valor comercial real.
6. Configurar `TRUSTED_PROXY_IPS` somente após confirmar os endereços confiáveis. Não confiar em `X-Forwarded-For` irrestritamente.
7. Preparar proteção criptográfica do Data Protection key ring antes de habilitar cookies em produção.
8. Aplicar migrations pendentes somente após backup e validação em banco de homologação.
9. Configurar webhook no Asaas com URL HTTPS e o mesmo token secreto.
10. Executar compra Sandbox completa, validar webhook e conferir pedido no banco.
11. Testar `/health` e `/health/ready`.
12. Fazer deploy controlado, validar login, logout, checkout, conta, pedidos e QR público.
13. Confirmar que páginas privadas não aparecem no índice de busca.
14. Guardar evidências dos testes e plano de rollback.

## 8. Classificação final

| Categoria | Situação |
|---|---|
| Implementado nesta revisão | Proteção explícita das nove rotas ERP, restrição de proxies encaminhados, TLS no resolvedor em produção, exportação JSON autenticada, página inicial de privacidade, 404, robots e sitemap |
| Implementado, mas não testado | Todas as alterações acima; execução .NET indisponível |
| Já existente no projeto, requer teste | Checkout PIX, reconciliação, webhook, autenticação e histórico de pedidos |
| Requer configuração externa | Render, NeonDB, Asaas, proxies confiáveis, backups, Data Protection criptografado, dados empresariais e canal do titular |
| Requer validação jurídica | Política de privacidade, retenção, bases legais, menores, CDC, arrependimento e reembolso |
| Não implementado | Exclusão/anonimização e painel administrativo LGPD, fluxo completo de reembolso, recuperação de senha, confirmação de e-mail, GA4/consentimento e processo completo para menores |

**Conclusão:** esta revisão melhora controles concretos e adiciona exportação de dados, mas não certifica o projeto como pronto para produção. As pendências bloqueadoras acima devem ser resolvidas e testadas antes da publicação.
