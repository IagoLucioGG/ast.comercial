# HANDOFF: contexto completo do projeto AST Comercial

Arquivo feito para passar o trabalho a outra pessoa ou a outra IA. Leia inteiro antes de mexer em qualquer coisa.
Última atualização: 20/12/2026, commit `b6af71a` na branch `feature/regras-fechamento-negocio`.

Se você é uma IA: o usuário escreve em pt-BR e quer respostas curtas e simples. Ele autorizou usar sub-agentes
em paralelo ("até 5") desde que "sem quebrar nada". O próximo passo combinado está na seção 9.

---

## 1. O que é o projeto

**AST Comercial** é um CRM que substitui a **Ploomes**. A meta do dono: "não posso estar atrás da Ploomes em nada".
O trabalho é guiado por um plano de paridade com a Ploomes (`docs/paridade-configuracao-ploomes.md`).

- **Backend:** .NET 10, EF Core, Npgsql (PostgreSQL), OData. Raiz do repositório: `C:\Projetos\ast.comercial`.
- **Front:** Vue 3 + Vite + TypeScript em `C:\Projetos\ast.comercial\AST.Comercial.Web`.
- **Protótipo de referência visual:** `C:\Projetos\ast_comercial_prot_tipo_interativo_v14.html` (fora do repositório).
- **Idioma do produto e dos textos:** pt-BR, com acentos, curtos e diretos.
- **Multiempresa:** cada registro tem `EmpresaId`, com filtro global no `AppDbContext`.

## 2. Estado atual

| Item | Valor |
|---|---|
| Branch de trabalho | `roni/melhorias-redesign-funcionalidades-integracoes` (mesmo histórico da antiga `feature/regras-fechamento-negocio`) |
| Último commit | veja `git log -1` (aceite do cliente, 21/12/2026) |
| Remoto | `origin` = `https://github.com/IagoLucioGG/ast.comercial.git` |
| **Push** | Feito em 21/12/2026, autorizado pelo dono. A branch acompanha `origin/roni/melhorias-redesign-funcionalidades-integracoes`; `git push` envia para lá. Só faça push quando o dono pedir. |
| Testes backend | 1.090 de 1.090 (xUnit, PostgreSQL real) |
| Testes front | 217 de 217 (vitest) |
| E2E | 104 (Playwright, Edge), dos quais 15 de aceite em `e2e/aceite-*.e2e.ts` |
| Aceite do cliente | `docs/aceite/` (174 cenários; comece por `00-indice.md`) |
| Fases da paridade | Fase 1 concluída (menos o que depende de Pedidos), Fase 2 concluída, Fase 3 quase toda |

Outras branches locais: `main`, `feature/prontidao-erp`, e as `wt/*` (worktrees temporários, seção 6).

### Regras que o dono impôs (respeite)
1. **Push só quando ele pedir.** O primeiro foi em 21/12/2026, na branch `roni/...`. (O arquivo de permissões dele também bloqueia
   `git push *`, `git reset --hard *`, `git clean *`, `Remove-Item -Recurse *` e `rm -rf *`.)
2. **Sem login pela Microsoft (SSO).** Decisão explícita. Para agenda, usa-se `.ics`.
3. Não quebrar nada: todo lote termina com backend, vitest e e2e verdes.
4. Antes de aplicar migrações no banco de desenvolvimento, fazer backup (`pg_dump`).
5. Não adicionar testes sem necessidade, exceto na tarefa de aceite (seção 9), onde foi pedido.

## 3. Ambiente (Windows, PowerShell 5)

- Windows PowerShell **5.1** (não é o pwsh 7). `&&` não funciona: use `;`.
- Scripts `.ps1` com acentos precisam de **UTF-8 com BOM**. Sem BOM, vira lixo (`Ã§`).
- Saída de comandos longos é instável: **escreva o resultado em arquivo** e leia depois.
- **Nunca deixe um comando passar de 120 s** (timeout). Da vez que isso aconteceu, o PostgreSQL local caiu
  (recebeu um Ctrl+C). Para esperar, use `Start-Sleep 100` em comandos com timeout 120000, em chamadas separadas.
- Comando longo (suíte, e2e, API, Vite) vai em processo de fundo.

### Portas e serviços (desenvolvimento)
| Serviço | Endereço |
|---|---|
| API | `http://localhost:5080` |
| Front (Vite) | `http://localhost:5173` |
| Mailpit (e-mails de teste) | `http://localhost:8025` (SMTP 1025) |
| PostgreSQL | `localhost:5432`, banco `ast_comercial` (testes usam `ast_comercial_testes`) |

Logins de demonstração: admin `admin@astcomercial.com` / `admin123`; vendedores `carlos@`, `wania@`, `rafael@`,
`juliana@astcomercial.com` / `Demo@2026!`.

### Subir e parar
```powershell
# API (em processo de fundo; cwd = C:\Projetos\ast.comercial)
$env:ASPNETCORE_ENVIRONMENT='Development'; $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'; dotnet run --urls http://localhost:5080 --no-launch-profile
# Front (cwd = AST.Comercial.Web)
npm.cmd run dev
# A API em execução trava o build. Pare antes de compilar:
Get-Process -Name 'AST.Comercial' | Stop-Process -Force
dotnet build -v q -nologo
```
O Playwright sobe o próprio servidor de produção do front; por isso o Vite de dev costuma cair durante o e2e.
Suba de novo depois.

### PostgreSQL local
- Binários: `$env:LOCALAPPDATA\AST.Comercial\pgsql\bin` (`psql`, `pg_dump`, `pg_ctl`, `pg_isready`).
- Dados: `$env:LOCALAPPDATA\AST.Comercial\pgdata`, log em `postgres.log`, senha em `appsettings.Development.json`
  (esse arquivo não vai para o git) e em `senha-postgres.txt`.
- Se cair: `pg_ctl.exe -D "...\pgdata" -l "...\postgres.log" start` e espere `pg_isready` aceitar conexões.
- Tabelas têm nome **singular** (`"Atividade"`, `"Automacao"`). Para SQL, grave num `.sql` e use `psql -f`.
- Backups: `$env:LOCALAPPDATA\AST.Comercial\backup-*.dump` (formato custom, restaura com `pg_restore`).

## 4. Comandos de verificação

| O quê | Comando | Observação |
|---|---|---|
| Build | `dotnet build -v q -nologo` | Pare a API antes |
| Backend completo | `powershell -ExecutionPolicy Bypass -File docs\handoff\scripts\teste.ps1` | ~12 min. Escreve `%TEMP%\telas\teste.txt` |
| Backend filtrado | o mesmo script com `-Filtro "FullyQualifiedName~Classe"` | |
| Ler o resultado | procurar `Total de testes\|Aprovados:\|Com falha\|EXIT=` em `teste.txt` | |
| Tipos do front | `npx.cmd vue-tsc --build` (em `AST.Comercial.Web`) | |
| Vitest | `npx.cmd vitest run` | |
| E2E | `npx.cmd playwright test` (em `AST.Comercial.Web`) | ~7 min, 89 testes, canal `msedge` |
| Migração pendente? | `dotnet ef migrations has-pending-model-changes --no-build` | precisa de `$env:PATH += ";$env:USERPROFILE\.dotnet\tools"` |

**Não rode duas execuções de teste ao mesmo tempo** (escrevem o mesmo `teste.txt` e travam).

Os scripts de apoio estão em `docs/handoff/scripts/`. Eles esperam a pasta `%TEMP%\telas` (crie se não existir).

## 5. Onde fica cada coisa

**Backend** (`C:\Projetos\ast.comercial`)
- `Controllers/`: rotas. OData em `/odata/...`, REST em `/api/...`, públicas em `/api/publico/...` (sem login).
- `Application/Servicos`, `Application/Interfaces`, `Application/Dtos`: regras e serviços.
- `Application/Documentos`: motor de documentos e modelos (proposta, PDF). `Application/Campos`: valores, máscara,
  unicidade, anexos, tipos raros, LGPD. `Application/Seguranca`: senha, TOTP, MFA. `Application/Mesclagem`,
  `FormulariosExternos`, `IntegracoesProntas`, `Negocios`, `Clientes`, `Importacoes`, `Produtos`, `Conta`.
- `Domain/Entidades/...`: entidades. `EntidadeAlvo` (enum) em `Domain/Entidades/Campos/Campo.cs`.
- `Infrastructure/Data`: `AppDbContext` (filtros globais, auditoria em `SaveChangesAsync`), `Migrations/`.
- `Infrastructure/Automacoes`: `CatalogoAutomacao` (gatilhos e ações), `MotorAutomacao`, agendador.
- `Infrastructure/Autorizacao`: `MapaPermissaoRotas` (rota → permissão), `PermissaoServico`, middleware.
- Outros: `Formulas`, `Email`, `Pdf` (Chromium), `Assinatura` (Clicksign, D4Sign), `Integracoes` (REST hooks),
  `Fusos`, `Arquivos` (armazenamento), `Middleware`.
- `Program.cs`: registro de serviços e modelo OData.
- `tests/AST.Comercial.Tests`: `Integracao/` (API real: `ApiFixture`, `TesteApi`, fakes como `CnpjFalso`),
  `Autorizacao/`, `Campos/`, `Documentos/`.

**Front** (`AST.Comercial.Web`)
- `src/views`, `src/components` (`admin/` = Configurações, `shared/`, `detalhe/`, `negocio/`, `funil/`, `propostas/`,
  `produtos/`, `mesclagem/`, `lgpd/`), `src/composables`, `src/services/api.ts`, `src/router`.
- `e2e/`: Playwright. `apoio.ts` e `preparar.setup.ts` (cria dados e as sessões salvas).
- Configurações do admin: `src/views/AdminView.vue` (lista de itens e slugs) e `components/admin/AdminPainel.vue`.

**Documentação existente** (`docs/`): `resumo-fases.md` (andamento e pendências, sempre atualizado),
`paridade-configuracao-ploomes.md` (tabela de itens e situação), `propostas-plano.md`, `propostas-guia.md`,
`revisao-ux-geral.md`, `revisao-ux-propostas.md`, `lacunas-crm.md`, `COMO-CONTINUAR.md` (antigo).
`mapeamento/analise/07-contrato-automacoes.md` documenta o contrato das automações.

## 6. Fluxo de trabalho com sub-agentes (como foi feito)

1. Antes de cada lote, os 5 worktrees ficam no commit atual: `docs/handoff/scripts/wt-reuso.ps1`
   (cria `C:\Projetos\wt\{funil,campos,email,conta,formularios}` e branches `wt/*`, copia
   `appsettings.Development.json`, liga `node_modules` por junction e gera `teste-wt.ps1` com banco de teste próprio
   `ast_comercial_{nome}_testes`). O primeiro setup é `wt-setup.ps1`.
2. Cada sub-agente recebe **um prompt completo** (contexto, tarefa, regras do ambiente, relatório final) e trabalha
   só no seu worktree, faz commit na sua branch `wt/*`, **sem rodar e2e** e sem subir API/Vite.
3. Integração, feita pelo agente principal, na branch `feature/regras-fechamento-negocio`:
   `git merge --no-ff wt/{nome}` (um por vez; script `merge-um.ps1`).
   - Conflito de texto simples (as duas partes são adições): `ambos.ps1` mantém os dois lados. Use `verconf.ps1`
     para ler os conflitos.
   - **Conflito no `AppDbContextModelSnapshot.cs`:** nunca edite à mão. Rode `snapshot-fix.ps1`: fica com o lado
     atual, gera uma migração temporária só para regenerar o snapshot, apaga a migração e confirma com
     `has-pending-model-changes`.
   - Confira se sobrou marcador de conflito: `git grep -n -E '^(<<<<<<<|>>>>>>>) '`. **Só então** faça o commit
     (houve um commit com marcadores por pressa; foi corrigido no commit seguinte).
4. Depois da integração: build, `has-pending-model-changes`, vue-tsc, vitest, backend completo, backup do banco de
   dev, subir a API (aplica as migrações), e2e completo, e um **smoke no navegador** (script temporário com
   Playwright que abre as telas novas e junta erros de console e HTTP ≥ 400; apague depois).
5. Atualizar `docs/resumo-fases.md` e `docs/paridade-configuracao-ploomes.md`, e commitar (`commit27.ps1` é o
   modelo: commit do código, depois commit dos docs com o hash).

Cada agente costuma escrever testes novos em arquivos novos e gerar **uma** migração com nome único.
Colunas lista com default `'{}'` são editadas à mão **na migração** (nunca no snapshot).

### Limpeza pendente
- `C:\Projetos\wt\*` (5 worktrees) e branches `wt/*` já estão integradas. O worktree `wt/seguranca` está "prunable".
  A regra de permissões do dono bloqueia `Remove-Item -Recurse`. Limpar com
  `git worktree remove --force C:\Projetos\wt\{nome}` e `git branch -d wt/{nome}`, ou pedir a liberação.
- Bancos de teste `ast_comercial_*_testes` e backups antigos (`backup-antes-*.dump`) podem ser apagados.
- Dados de teste no banco de dev: formulários e clientes "Smoke FX…" (do smoke). Posso desativar se pedir.

## 7. O que foi feito (histórico por lote)

**Trilha de propostas (P1 a P6)** e duas revisões de UX (propostas e geral): ver `docs/propostas-plano.md`,
`docs/revisao-ux-propostas.md`, `docs/revisao-ux-geral.md` (os 2 lotes de UX estão todos tratados).

**Fase 1 (itens P1 da paridade):** perfis e escopo por ação, colaboradores, funil (quem vê, ganhar só na última
etapa, remanejamento, motivos por funil), tipos de atividade configuráveis, campos (obrigatório, MultiLista,
Referência, permissão por campo), formulários nas telas e por funil, fórmulas e regras de campo, checklist com
campos, listas de preço, visões compartilhadas, regras de aprovação do negócio, auditoria das ações de automação.

**Lote de 20/12/2026 (Fase 2 e 3), cada um com backend + vitest + e2e verdes:**
- **Lote 1 (segurança, e-mail, funil, campos, conta):** política de senha e MFA (TOTP); ação "Enviar e-mail" e
  e-mail aos aprovadores (com variáveis e duplicar regra); opções do funil (pode ganhar/perder/gerar propostas,
  Kanban/Tabela, prazo da etapa e gatilho "Vencido"); máscara, "Valor único", dica, largura e interruptor nos
  campos; fuso da conta, transferir carteira ao inativar, permissões gerais do perfil.
- **Lote 2:** mesclagem de clientes, contatos e negócios com varredura de duplicados; formulários externos públicos
  (`/f/{token}`); anexo, vários valores, listas de opções, limitar itens e seção "visível para"; condição por
  fórmula, "Etiqueta adicionada/removida", etiqueta por entidade, tipos de interação; metas personalizadas e status
  por funil.
- **Lote 3:** kits de produto e campos por grupo; escopo de equipe e módulos por perfil e por empresa; modelos de
  proposta por tipo com formulário por modelo; nomenclatura, ícone, cor e botões do funil, tabela por funil;
  logout correto, QR do MFA, anexo obrigatório, "Registrar interação".
- **Lote 4:** assinatura eletrônica (Clicksign, D4Sign); integrações prontas (RD Station, chaves de API, REST hooks
  para Zapier/Make/n8n, agenda `.ics`, dedup por usuário de integração); aparência (white label), idioma/região,
  acesso do suporte, e-mails enviados; tipos Duração, Cor, Data relativa, Consentimento e Assinatura, LGPD, título
  do campo em en-US e es, campos em usuário e equipe; destaque de "não lidos", usuário de automação, janela do
  produto, proposta em tela cheia, campos do card.

Detalhe por item: coluna "Situação" de `docs/paridade-configuracao-ploomes.md`.

## 8. Pendências e riscos conhecidos

**Lista completa e priorizada:** `docs/pendencias/2026-12-21-avaliacao-de-pendencias.md` (avaliação de
21/12/2026). Nova avaliação = arquivo novo na mesma pasta. O resumo abaixo é só orientação.

**Falta da paridade:** tudo que depende de **Pedidos/Venda** (módulo pausado); tipo **acumulador** (2.14); gatilho
"**Campo alterado**" (5.1, 5.5); ação **WhatsApp e cadência** (5.5); **interface em outros idiomas** (6.3, hoje só
formatos regionais); **ambiente de testes (sandbox)** (11.6); integrações Google Agenda/Outlook por OAuth (só `.ics`).

**Bug antigo, não corrigido (precisa de decisão do dono):** alterar o cadastro de um **Campo** grava na auditoria
`EntidadeAlvo` do campo (ex.: Cliente) com o **id do campo**. Resultado: o histórico do cliente nº 3 mostra a
alteração do campo nº 3. Correção: criar um valor próprio (`Campo`) em `EntidadeAlvo`. O enum aparece também nas
telas de campos, então é mudança com efeito amplo.

**Para produção (configuração):**
- `DataProtection:Pasta` (pasta persistente; sem ela, o MFA e segredos cifrados se perdem a cada publicação).
- `Arquivos:Pasta` (anexos, assinaturas; persistente, com backup) e proxy aceitando corpo de ~26 MB.
- `App:UrlPublica` (links em e-mails, logo nos e-mails, webhook da D4Sign).
- `Email:Smtp` (SES). Chromium instalado no servidor (PDF).
- `Suporte:ChavePlataforma` (24+ caracteres) para o acesso do suporte.
- Atrás de balanceador: cabeçalhos encaminhados para gravar o IP real no aceite e no limite de taxa.
- Hospedagem do front não pode mandar `X-Frame-Options: DENY` em `/f/*` (iframe do formulário externo).

**A conferir com conta real:** Clicksign e D4Sign (webhook, status, download do PDF assinado); RD Station (formato
do payload de conversão em `RdStationPayload.cs`). Os adaptadores só foram testados com HTTP falso.

**Limites conhecidos:** login sem a marca da empresa (não há subdomínio); logo enviada não entra nos PDFs;
e-mail de automação pode se perder se o processo cair entre o commit e o envio; "Valor único" sem índice no banco;
exportar depende do cabeçalho `X-Exportacao`; REST hooks só para quem vê a entidade com escopo "Todos";
filtro de itens de campo lê até 1.000 candidatos.
Lista completa em `docs/resumo-fases.md`, seção "Pendências conhecidas".

## 9. Aceite do cliente (FEITO em 21/12/2026) e próximos passos

> Pedido do dono: "Documenta tudo que foi feito, inclusive bem detalhado os pontos de aceite de cliente, e reveja
> se os testes automatizados estão cobrindo tudo."

**Concluído.** `docs/aceite/00-indice.md` traz o roteiro de homologação, os serviços externos de cada cenário, as
**18 decisões que o cliente precisa tomar** e os 4 defeitos corrigidos na revisão. Os 5 documentos de área estão
na tabela abaixo. Para refazer ou ampliar, use o mesmo prompt-base.

**Próximos passos possíveis (aguardam o dono):**
1. As 18 decisões de `docs/aceite/00-indice.md`, seção 4 (ex.: tela de montagem de kit, "Esqueci minha senha",
   revogar o token de acesso na troca de senha, meta da empresa igual para todos, auditoria de campos).
2. O que falta da paridade (seção 8).
3. Push da branch (só com autorização).

Divisão usada (5 áreas, 1 documento cada em `docs/aceite/`):

| Worktree | Documento | Prefixo | Área |
|---|---|---|---|
| `email` | `02-propostas-aprovacoes.md` | PRO | Propostas, aprovações, assinatura eletrônica |
| `formularios` | `04-automacoes-integracoes.md` | AUT | Automações, etiquetas, integrações, importação |
| `campos` | `03-campos-formularios-produtos.md` | CAM | Campos, formulários, formulários externos, produtos |
| `conta` | `05-seguranca-administracao.md` | ADM | Login, segurança, perfis, módulos, conta, suporte, Ast |
| `funil` | `01-comercial.md` | COM | Negócios, funis, clientes, atividades, metas, mesclagem |

O prompt-base, com a estrutura exata do documento de aceite e as regras, está em
`docs/handoff/prompt-aceite-base.md`. Substitua `{WT}`, `{ARQUIVO}`, `{PREFIXO}` e `{AREA}` e acrescente a lista da
área. Cada documento: visão geral, o que foi entregue, configuração de produção, **roteiro de aceite do cliente**
(cenários `PREFIXO-NN` com objetivo, pré-condições, passos com nomes exatos de botões, resultado esperado e cobertura
automatizada), matriz de cobertura, lacunas e testes adicionados, pendências. Máximo de 3 e2e novos por área, em
`e2e/aceite-{area}.e2e.ts`, que o integrador roda e corrige.

Os e2e escritos pelos sub-agentes **nunca foram rodados por eles**: na integração, 5 dos 15 falharam por detalhes
do próprio teste e foram ajustados. Rode sempre os `e2e/aceite-*.e2e.ts` depois de integrar.

Se o limite de uso acabar, rode as áreas **uma de cada vez** (ou 2 em paralelo) em vez de 5. Se a rede cair, os
agentes param sem commit: confira `git status` em cada worktree antes de relançar.

## 10. Armadilhas que já custaram tempo

- Heredoc/`-Pattern` com aspas `\"` desbalanceadas quebra o parser de comandos; use arquivos `.ps1`.
- `str_replace` funciona em arquivo CRLF. `Get-Content` sem `-Encoding UTF8` mostra acento quebrado (só na tela).
- Ao integrar duas branches com coluna nova em tabela de auditoria, a consulta SQL crua do
  `RegistrosAlteracaoController` precisa listar a coluna nova (foi o 500 do lote 4).
- Os arquivos de teste de e2e compartilham dados do banco de dev; limpe o que criar.
- O Vite de dev cai quando o Playwright roda. Suba de novo.
- API ligada trava o `dotnet build`.
- `teste.ps1` precisa existir em `%TEMP%\telas` (já sumiu uma vez). A cópia está em `docs/handoff/scripts/`.
- Commits dos agentes ficam nas branches `wt/*`; só vão para a branch principal quando você faz o merge.
