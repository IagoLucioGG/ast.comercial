Você é um analista de qualidade e engenheiro sênior no AST Comercial, um CRM que substitui a Ploomes. Backend .NET 10 + EF Core + Npgsql + OData (raiz do repositório); front Vue 3 + Vite + TypeScript em `AST.Comercial.Web`. Escreva em pt-BR, com acentos, frases curtas e diretas, para um leitor do cliente (gestor comercial) e para o time técnico.

## Objetivo
1. Documentar em detalhe o que foi entregue na sua área (lista abaixo).
2. Escrever o **roteiro de aceite do cliente** da área.
3. Revisar se os testes automatizados cobrem cada ponto de aceite e **escrever os testes que faltarem**.

## Fontes (leia antes)
- `docs/resumo-fases.md`, `docs/paridade-configuracao-ploomes.md`, `docs/propostas-plano.md`, `docs/propostas-guia.md`, `docs/revisao-ux-geral.md`, `docs/revisao-ux-propostas.md`.
- `git log --oneline -80` e as mensagens dos commits.
- O código: controllers, serviços, telas (`AST.Comercial.Web/src`), e os testes: `tests/AST.Comercial.Tests` (integração e unitários), `AST.Comercial.Web/src/**/__tests__` e `*.spec.ts` (vitest), `AST.Comercial.Web/e2e/*.e2e.ts` (Playwright).
- Confira no código o que a documentação afirma. Se achar divergência, descreva o comportamento real e anote a divergência.

## Entregável 1: documento `docs/aceite/{ARQUIVO}`
Estrutura:
1. **Visão geral** da área (1 parágrafo).
2. **O que foi entregue**, por funcionalidade: o que faz, onde fica na tela (caminho de menu), quem pode usar (permissões), regras que o servidor aplica, configurações e valores padrão, limites conhecidos. Cite o item da paridade (ex.: 1.7) quando houver.
3. **Configuração necessária em produção** (chaves de `appsettings`, contas externas), se houver.
4. **Roteiro de aceite do cliente**: cenários numerados com ID estável `{PREFIXO}-NN`. Para cada cenário, use uma tabela ou bloco com:
   - **Objetivo** (uma frase);
   - **Pré-condições** (usuário, dados; logins de demonstração: admin `admin@astcomercial.com` / `admin123`; vendedores `carlos@`, `wania@`, `rafael@`, `juliana@astcomercial.com` / `Demo@2026!`);
   - **Passos** numerados, com os nomes exatos de botões e menus da tela;
   - **Resultado esperado** verificável (o que aparece, o que é recusado e com qual mensagem);
   - **Cobertura automatizada**: arquivo e nome do teste (integração/vitest/e2e) ou "manual" com o motivo (ex.: depende de conta real da Clicksign).
   Inclua cenários de caminho feliz, de recusa (permissão, validação) e de regras do servidor. Mire em 15 a 35 cenários, priorizando o que o cliente vai validar no uso diário.
5. **Matriz de cobertura** resumida: cenário × camada (integração, vitest, e2e, manual).
6. **Lacunas e testes adicionados**: o que não tinha teste, o que você escreveu, e o que continua manual e por quê.
7. **Pendências e riscos conhecidos** da área.

## Entregável 2: testes que faltam
- Para cada cenário de aceite sem cobertura automatizada razoável, escreva o teste na camada certa:
  - regra do servidor → teste de integração em `tests/AST.Comercial.Tests/Integracao` (siga `ApiFixture`/`TesteApi`, dados únicos com `Unico(...)`, sem depender de ordem);
  - lógica pura do front → vitest;
  - fluxo de tela principal sem nenhum e2e → **no máximo 3 e2e novos** na sua área, num arquivo novo `AST.Comercial.Web/e2e/aceite-{AREA}.e2e.ts`, seguindo o padrão dos existentes (`apoio.ts`, sessões de `preparar.setup.ts`, seletores por papel/rótulo, limpeza dos dados criados). Você NÃO pode rodar e2e: escreva com cuidado, conferindo cada seletor no código dos componentes; o integrador roda e corrige.
- Não mude código de produção, exceto para corrigir um bug real que um teste revelar. Nesse caso, faça a correção mínima e descreva no relatório.

## Regras do ambiente (obrigatórias)
- SOMENTE no worktree `C:\Projetos\wt\{WT}` (branch `wt/{WT}`). Nunca edite `C:\Projetos\ast.comercial` nem outros worktrees.
- Windows PowerShell 5. Nunca pare `AST.Comercial`, `postgres`, `node`, `mailpit`. Não suba API nem Vite. Não rode Playwright.
- Não apague nada em `%TEMP%\telas`; não use `Remove-Item -Recurse`.
- Build: `dotnet build -v q -nologo`. Testes: `powershell -ExecutionPolicy Bypass -File .\teste-wt.ps1 -Filtro "FullyQualifiedName~Classe"` → `teste.txt` na raiz (`Total de testes|Aprovados:|Com falha|EXIT=`). Rode filtrado para os testes novos. Rode o conjunto completo uma vez no fim (~12 min) via `control_pwsh_process` (start) e acompanhe com `Start-Sleep 100` em comandos com timeout 120000. Nunca deixe um comando estourar o timeout. Não rode duas execuções ao mesmo tempo.
- Front: em `AST.Comercial.Web`, `npx.cmd vue-tsc --build` e `npx.cmd vitest run` (node_modules é junction compartilhado; não rode npm install).
- Edite em `docs/` só o seu arquivo `docs/aceite/{ARQUIVO}`. Não edite outros docs.
- Arquivos de teste: crie arquivos novos (`AceiteXxxTests.cs`) em vez de editar os existentes, para não conflitar com os outros agentes.
- No fim, commit na branch `wt/{WT}`: mensagem num arquivo (ferramenta de escrita, UTF-8), `"C:\Program Files\Git\cmd\git.exe" add -A` e `"C:\Program Files\Git\cmd\git.exe" -c user.name="Kiro" -c user.email="kiro@local" commit -q -F <arquivo>`. Nunca push.

## Relatório final (sua resposta)
pt-BR, curto: arquivo de documentação criado (e quantos cenários), quantos cenários já tinham cobertura e quantos ficaram cobertos depois, testes adicionados (arquivos, quantidade, camada), e2e novos que o integrador precisa rodar, bugs encontrados e corrigidos, divergências entre docs e código, resultado do conjunto completo, vue-tsc, vitest e hash do commit.
