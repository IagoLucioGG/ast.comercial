# Avaliação de pendências: 21/12/2026

## Sobre este documento

| | |
|---|---|
| **Data da avaliação** | 21/12/2026 |
| **Branch** | `roni/melhorias-redesign-funcionalidades-integracoes` |
| **Commit avaliado** | `4b007fb` |
| **Situação dos testes na data** | backend 1.090 de 1.090, vitest 217 de 217, e2e 104 de 104 |

Este arquivo lista **tudo o que ficou pendente** no AST Comercial na data acima, para decidir o que fazer antes de
colocar o sistema em uso e o que fica para depois. Ele é uma fotografia: quando uma pendência for resolvida, anote
a data e o commit na coluna "Situação" em vez de apagar a linha. Uma nova avaliação deve virar um arquivo novo
nesta pasta (`docs/pendencias/AAAA-MM-DD-avaliacao-de-pendencias.md`).

**Como foi feita:** leitura de `docs/resumo-fases.md` (seção "Pendências conhecidas"), da tabela de situação de
`docs/paridade-configuracao-ploomes.md` (itens ❌, 🟡 e ⛔), das seções "Pendências e riscos" e "Divergências" dos 5
documentos de aceite em `docs/aceite/` e das 18 decisões de `docs/aceite/00-indice.md`. Itens repetidos entre as
fontes aparecem uma vez só.

**Legenda**
- **Prioridade:** 🔴 bloqueia produção · 🟠 alta · 🟡 média · ⚪ baixa.
- **Esforço:** P (até 1 dia) · M (alguns dias) · G (uma semana ou mais).
- **Onde:** documento com o detalhe.

---

## 1. Bloqueia a produção (configuração e segurança)

Não são funcionalidades novas: sem estes itens, o sistema não deve ir ao ar.

| # | Pendência | Por que bloqueia | Prioridade | Esforço | Onde |
|---|---|---|---|---|---|
| 1.1 | Trocar `Jwt:Chave` do `appsettings.json` | A chave que assina os tokens de acesso é de exemplo e está no repositório. Quem a conhece pode forjar login. | 🔴 | P | aceite 05 |
| 1.2 | Configurar `DataProtection:Pasta` (pasta persistente) | Sem ela, a cada publicação se perdem o MFA de todos os usuários, as credenciais da assinatura eletrônica e os segredos dos REST hooks. | 🔴 | P | HANDOFF §8 |
| 1.3 | Configurar `Arquivos:Pasta` (persistente, com backup) e proxy aceitando ~26 MB | Anexos e assinaturas desenhadas ficam em disco; sem pasta persistente se perdem. | 🔴 | P | resumo-fases |
| 1.4 | Configurar `Email:Smtp` (SES) e `App:UrlPublica` (HTTPS) | Sem SMTP nenhum e-mail sai (proposta, aprovação, automação). Sem URL pública os links dos e-mails e o webhook da D4Sign não funcionam. | 🔴 | P | HANDOFF §8 |
| 1.5 | Instalar Chromium no servidor | PDF da proposta, comprovante do aceite e envio para assinatura respondem 503 sem ele. | 🔴 | P | aceite 02 |
| 1.6 | Cabeçalhos encaminhados do balanceador (`X-Forwarded-For`) | Sem eles, o IP gravado no aceite da proposta e nos acessos é o do balanceador, e os limites de taxa (formulário externo, RD Station, login) tratam todos como um só IP. | 🔴 | P | aceite 02, 04, 05 |
| 1.7 | Hospedagem do front sem `X-Frame-Options: DENY` em `/f/*` | O formulário externo incorporado no site do cliente (iframe) não abre. | 🟠 | P | resumo-fases |
| 1.8 | Definir `Suporte:ChavePlataforma` (24+ caracteres) | Sem ela, o acesso do suporte fica desligado (rota responde 404). Só bloqueia se o suporte for usado. | 🟡 | P | aceite 05 |
| 1.9 | Vulnerabilidades do `npm audit` (vite, vue, monaco) | Dependências do front com alertas conhecidos. Atualizar e testar. | 🟠 | M | resumo-fases |

## 2. Validação com contas reais (antes de prometer ao cliente)

Os adaptadores foram testados só com respostas simuladas. Precisam de uma rodada com conta de teste do provedor.

| # | Integração | O que conferir | Prioridade | Esforço | Onde |
|---|---|---|---|---|---|
| 2.1 | **Clicksign** | Formato do webhook v3, cabeçalho `Content-Hmac`, eventos do envelope (assinatura e recusa), link do PDF assinado, prazo. Campos marcados `CONFERIR` no código. | 🟠 | M | aceite 02 (PRO-30 a 33) |
| 2.2 | **D4Sign** | Lista de cofres, signatários, status (4 e 5 concluído, 6 cancelado), download do PDF, HMAC do webhook (UUID + cryptKey). | 🟠 | M | aceite 02 (PRO-30 a 33) |
| 2.3 | **RD Station Marketing** | Payload real de conversão (`leads[]`, `uuid`, `last_conversion`, `custom_fields`) em `RdStationPayload.cs`. | 🟠 | P | aceite 04 (AUT-26) |
| 2.4 | **Zapier / Make / n8n** | Assinar um REST hook e receber o evento com HMAC; usar a chave de API. | 🟡 | P | aceite 04 (AUT-28, 31) |
| 2.5 | **Agenda `.ics`** no Google Agenda e no Outlook | Assinar o calendário e ver as atividades no fuso certo. | 🟡 | P | aceite 04 (AUT-32) |
| 2.6 | **Ploomes** (importar campos) | Conta em servidor diferente de `api2-s08-public.ploomes.com` falha. | 🟡 | P | aceite 04 (AUT-35) |

## 3. Funcionalidades que faltam para a paridade com a Ploomes

| # | Funcionalidade | Situação | Prioridade | Esforço | Item da paridade |
|---|---|---|---|---|---|
| 3.1 | **Módulo de Pedidos/Venda** e o que depende dele | Pausado (hoje a venda vai para o ERP). Faltam: nova venda ao ganhar (1.20), escopo de pedidos (3.4), regras de aprovação em venda e documento (4.2). | 🟠 | G | 1.20, 3.4, 4.2 |
| 3.2 | **Ação WhatsApp e cadência** nas automações | Não existe. | 🟠 | G | 5.5 |
| 3.3 | **Gatilho "Campo alterado"** e operadores "Mudou para / Mudou de" | Não existe; hoje só "Editado" com filtro pelo valor atual. | 🟠 | M | 5.1 |
| 3.4 | **Tipo de campo acumulador** (soma/contagem de outra entidade com filtro) | Não existe. | 🟡 | G | 2.14 |
| 3.5 | **Interface em inglês e espanhol** | Só os formatos (número, moeda, data, telefone) mudam. Falta `vue-i18n`, textos do servidor, e-mails, valor por extenso e e2e traduzidos. | ⚪ | G | 6.3 |
| 3.6 | **Ambiente de testes (sandbox)** | Não existe. Testes de aceite devem usar títulos com marcas únicas para não disparar regras reais. | ⚪ | G | 11.6 |
| 3.7 | **Tela de montagem de kit de produto** | Cálculo, escolha de partes e documento funcionam; montar o kit só pela API (`PUT /odata/Produtos@Kit({id})`). | 🟠 | M | 8.3 |
| 3.8 | **"Esqueci minha senha"** | Não existe; o administrador redefine. | 🟠 | M | 6.4 |
| 3.9 | **Tela de configuração de integrações** (fluxos, mapeamentos, webhook de entrada) | A tela só lista; criar é pela API. | 🟡 | M | 11.1 |
| 3.10 | **Tela de auditoria geral** | O item "Registro de alterações" abre a lista de atividades; a auditoria fica só na aba Histórico de cada registro. | 🟠 | M | aceite 05 |
| 3.11 | **Ações de automação "em breve"** | Notificar usuário, Criar contato, Criar proposta, Criar negócio, Gerar documento. | 🟡 | M | 5.2 |
| 3.12 | **DocuSign** | Não existe (pede OAuth com JWT RSA). Só Clicksign e D4Sign. | ⚪ | G | 9.3 |
| 3.13 | **Foto do usuário por arquivo** | Só por URL. | ⚪ | P | 3.10 |
| 3.14 | **Lista de sessões ativas / "sair de todos os dispositivos"** | Não existe. | ⚪ | M | aceite 05 |
| 3.15 | **Marca da empresa na tela de login e logo enviada nos PDFs** | Login sem marca (não há subdomínio); PDFs usam a "URL da logo". | ⚪ | M | aceite 05 |
| — | **Login pela Microsoft (SSO)** | **Fora do escopo por decisão do cliente.** Não fazer. | — | — | 6.6 |

## 4. Decisões que o dono/cliente precisa tomar

Pontos em que o sistema funciona de um jeito e o cliente pode esperar outro. Detalhe em `docs/aceite/00-indice.md`,
seção 4.

| # | Assunto | Como está hoje | Opção a decidir | Prioridade | Esforço se mudar |
|---|---|---|---|---|---|
| 4.1 | Token após trocar a senha, redefinir MFA ou sair | Só o token de renovação é revogado; o de acesso vale até 60 min. Inativar corta na hora. | Revogar na hora (exige checar a sessão em toda chamada). | 🟠 | M |
| 4.2 | Bug antigo de auditoria de campos | Alterar o cadastro de um campo aparece no histórico do registro com o mesmo número (ex.: campo nº 3 → cliente nº 3). | Criar um valor próprio para Campo em `EntidadeAlvo`. | 🟠 | M |
| 4.3 | Meta da empresa | O realizado conta o que **quem consulta** enxerga: admin e vendedor veem números diferentes. No filtro Equipe aparecem metas de todas as equipes. | Mostrar o total da empresa para todos. | 🟠 | P |
| 4.4 | Aceite da proposta sem assinatura desenhada | A tela do link exige; o servidor aceita sem. | Exigir no servidor. | 🟡 | P |
| 4.5 | Tipos de regra de aprovação | "Bloqueio" e "Controle de alçada" fazem o mesmo; "Alerta" não tem efeito. | Dar comportamento próprio a cada um ou remover da tela. | 🟡 | M |
| 4.6 | Produto sem validação no servidor | Nome vazio e preço negativo só são barrados na tela; integrações podem gravar. Excluir grupo não olha produtos. | Validar no servidor. | 🟡 | P |
| 4.7 | Obrigatório marcado no formulário de cadastro | Conferido só na tela (cliente, contato, produto, atividade). | Conferir no servidor. | 🟡 | M |
| 4.8 | Resumo (briefing) | Só aparece com o módulo Ast ligado, embora não use IA. | Desvincular do módulo Ast. | ⚪ | P |
| 4.9 | Importação para vendedor | O perfil Vendedor padrão não vê nem usa Importação. | Liberar no perfil padrão. | ⚪ | P |
| 4.10 | Importar da Ploomes | Só a definição de campos, no navegador, com a API Key no `localStorage`. | Mover para o servidor e importar dados. | 🟡 | G |
| 4.11 | Líder de equipe | O papel "Responsável (líder)" não dá permissão. | Dar permissões ao líder. | ⚪ | M |
| 4.12 | Largura do campo no formulário | 1 a 3 colunas (a paridade cita 1 a 4); o servidor não confere. | Aceitar 4 e validar. | ⚪ | P |
| 4.13 | D4Sign sem detecção de recusa | Recusa aparece como cancelamento. | Aceitar ou tratar o evento próprio. | ⚪ | P |
| 4.14 | Validade de senha em contas antigas | Ligar a validade vence na hora as contas antigas (data da senha = criação da conta). | Começar a contar da data em que a política for ligada. | 🟡 | P |

## 5. Limites técnicos e riscos conhecidos

| # | Limite | Efeito | Prioridade | Esforço |
|---|---|---|---|---|
| 5.1 | "Valor único" sem índice no banco | Dois envios simultâneos podem gravar o mesmo valor. No cliente novo, o valor é gravado depois do cadastro. | 🟡 | M |
| 5.2 | E-mail da automação entre o commit e o envio | Se o processo cair nesse intervalo, o e-mail se perde (no máximo uma vez). | 🟡 | M |
| 5.3 | Envio para assinatura sem índice único | Dois cliques ao mesmo tempo podem criar dois envelopes. | 🟡 | P |
| 5.4 | Limites de taxa em memória (formulário externo, RD Station) | Reiniciar a API zera a contagem. Com mais de uma instância, cada uma conta separado. | 🟡 | M |
| 5.5 | Importação e integrações gravam campos personalizados sem obrigatório e permissão por campo | Dados entram sem as regras da tela. | 🟡 | M |
| 5.6 | Importação não respeita o remanejamento do funil | A automação "Mover etapa" respeita; a planilha não. | ⚪ | P |
| 5.7 | Fórmulas condicionais no cadastro novo | Ocultar, obrigar e bloquear só valem depois de salvar. | ⚪ | M |
| 5.8 | Anexo no cadastro novo | Se o envio falhar, o registro fica salvo sem o arquivo (a tela avisa). Arquivos de registros excluídos não são apagados do disco. | ⚪ | M |
| 5.9 | Bloqueio de exportação | Depende do cabeçalho `X-Exportacao` enviado pela tela; quem chama a API direto não é barrado. | 🟡 | M |
| 5.10 | REST hooks | Entregam todos os registros da empresa; só quem vê a entidade com escopo "Todos" pode assinar. | ⚪ | M |
| 5.11 | Webhook de entrada após mesclagem | O cliente que fica leva a última chave externa enviada pelo ERP; com dois cadastros no ERP, a chave alterna. | ⚪ | M |
| 5.12 | Limites de consulta | Filtro de itens de campo: até 1.000 candidatos. Indicadores: até 500 negócios. "Com novidades": até 400 ids. Tabela de usuários: 100 primeiros. Briefing: 300 negócios de maior valor. | ⚪ | M |
| 5.13 | Cliente/contato reaproveitado pelo formulário externo | Não é atualizado com os dados novos. | ⚪ | P |
| 5.14 | Lista de ícones do funil duplicada | Existe no servidor e no front; se divergirem, o servidor recusa o ícone. | ⚪ | P |
| 5.15 | Mesclagem | Dispara "Removido" no registro que sai; a varredura de duplicados só existe em Configurações (admin). | ⚪ | P |
| 5.16 | Atividade com mais de um vínculo | A API aceita cliente e negócio juntos; só o formulário limita a um. | ⚪ | P |
| 5.17 | PDFs simultâneos | Limite de 2 ao mesmo tempo, com cache de 10 min; picos enfileiram. | ⚪ | M |
| 5.18 | Condição de automação por tipo de atividade | Pede o id do tipo (sem lista). | ⚪ | P |

## 6. Documentação que precisa ser corrigida

| # | Arquivo | Correção |
|---|---|---|
| 6.1 | `docs/propostas-plano.md`, `docs/propostas-guia.md` | Ainda dizem que a ação "Enviar e-mail" das automações está desligada (foi ligada no lote 1). |
| 6.2 | `docs/propostas-plano.md`, `docs/paridade-configuracao-ploomes.md` | DocuSign aparece como coberto; só existem Clicksign e D4Sign. |
| 6.3 | `docs/paridade-configuracao-ploomes.md` | "Listas de preço" em propostas: o preço por lista vale só nos itens do negócio. Item 6.5 ainda cita "sem QR code". |
| 6.4 | `docs/aceite/02-propostas-aprovacoes.md` | Cita a corrida em "Revisar" como pendente; foi corrigida na integração (commit `f7012b5`). |
| 6.5 | Tela de fluxos de aprovação (`AdminView`) | A descrição cita só propostas, embora negócio também seja suportado. |
| 6.6 | Menu "Registro de alterações" | A descrição promete auditoria, mas abre a lista de atividades (ver 3.10). |

## 7. Arrumação do ambiente

| # | Item | Prioridade |
|---|---|---|
| 7.1 | Abrir o pull request de `roni/melhorias-redesign-funcionalidades-integracoes` para a `main` e revisar. | 🟠 |
| 7.2 | Remover os worktrees `C:\Projetos\wt\*` e as branches locais `wt/*` (já integradas; `git worktree remove --force` e `git branch -d`). | ⚪ |
| 7.3 | Apagar os bancos de teste `ast_comercial_*_testes` e backups antigos em `%LOCALAPPDATA%\AST.Comercial\backup-*.dump`. | ⚪ |
| 7.4 | Desativar no banco de desenvolvimento os formulários e clientes "Smoke FX…" criados nos testes de tela. | ⚪ |
| 7.5 | Apagar o arquivo solto `C:\Projetos\AceiteCamposTests.cs` (2,7 MB, saída de build de um worktree, fora do repositório). | ⚪ |
| 7.6 | A branch antiga `feature/regras-fechamento-negocio` (local) tem o mesmo histórico da `roni/...` e pode ser removida. | ⚪ |

## 8. Resolvido durante esta avaliação

| Item | Commit |
|---|---|
| Webhook de entrada de Integrações sem empresa (nunca processava) | `2144fbc` |
| Gatilho errado em "Automações em execução" | `2144fbc` |
| Pedido gerado a partir de um Documento | `00fc89b` |
| Duas revisões simultâneas da mesma proposta | `f7012b5` |
| Primeiro push para o GitHub (branch `roni/...`) | `4b007fb` |

## 9. Ordem sugerida

1. Seção 1 inteira (configuração e segurança de produção), começando por 1.1 e 1.2.
2. Seção 2 (contas reais), junto com a homologação do cliente (`docs/aceite/00-indice.md`).
3. Decisões 4.1, 4.2 e 4.3 (as mais visíveis para o cliente).
4. Funcionalidades 3.3 (Campo alterado), 3.7 (tela de kit), 3.8 (Esqueci minha senha) e 3.10 (auditoria).
5. Depois: 3.2 (WhatsApp), 3.4 (acumulador) e 3.1 (Pedidos), que são as maiores.
