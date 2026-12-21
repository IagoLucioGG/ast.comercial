# Resumo por fases

> **Para continuar o trabalho em outra sessão ou com outra IA, comece por `docs/handoff/HANDOFF.md`**
> (ambiente, comandos, fluxo com sub-agentes, estado, pendências e a próxima tarefa).
> **Pendências consolidadas e priorizadas:** `docs/pendencias/` (última avaliação: `2026-12-21-avaliacao-de-pendencias.md`).

Acompanha a execução do plano de paridade com a Ploomes (`docs/paridade-configuracao-ploomes.md`).
Atualizado a cada bloco entregue. Commits só locais, na branch `feature/regras-fechamento-negocio`.

**Legenda:** ✅ entregue · 🟡 parcial · 🔄 em andamento · ⏳ a fazer

Última atualização: 20/12/2026. Fase 1 concluída, exceto o que depende do módulo de pedidos (pausado) e da mesclagem.

---

## Fase 1: o que o vendedor e o gestor sentem todo dia (P1)

| # | Bloco | Itens | Situação | Commits |
|---|---|---|---|---|
| 1 | Perfis personalizados, escopo por ação e permissões de ação | 3.2, 3.3, 3.4, 3.7 | 🟡 falta escopo em pedidos (módulo pausado); "mesclar" entrou no lote 2 da Fase 2 | `bcf703e`, `2237d66` |
| 2 | Colaboradores em negócio e cliente | 3.5 | ✅ | `225cbca` |
| 3 | Funil: quem vê, ganhar só na última etapa, remanejamento, motivos de perda por funil | 1.5, 1.6, 1.8, 1.9 | ✅ | `c328068` |
| 4 | Tipos de atividade configuráveis | 7.2 | ✅ | `e20e0e8` |
| 5 | Campos: obrigatório aplicado, MultiLista, referência a entidade, permissão por campo | 2.3, 2.9, 2.12, 2.6 | ✅ | `d5caa80`, `90fb383` |
| 6 | Formulários renderizados nas telas e formulário por funil | 2.7, 1.11 | ✅ | `186d6f0`, `aa87c55` |
| 7 | Fórmulas e regras de campo executadas, checklist com campos | 2.4, 2.5, 1.19 | ✅ | `da2a478`, `1d55539`, `2f9421f`, `528753a` |
| 8 | Listas de preço no admin, visões compartilhadas, bug da meta | 8.2, 10.2, 9.4 | ✅ | `d794b94`, `49b7324` |
| 9 | Regras de negócio e aprovação para negócio e venda | 4.2 | 🟡 negócio pronto; faltam venda (pedido) e documento | `c6cbb01` |
| 10 | Senha forte e MFA | 6.4, 6.5 | ✅ (QR code desde o lote 3) | `d030a4e` |
| 11 | Auditoria das ações de automação | 5.2 | ✅ (Enviar e-mail ligada) | `c51efc3`, `d030a4e` |

### O que cada bloco entregou

**1. Perfis e permissões.** Perfis criados do zero ou duplicados, renomear, excluir transferindo os usuários.
Escopo separado para ver, editar e excluir (todos, equipe, próprios, nenhum) em negócios, atividades,
clientes, contatos e propostas. Permissões próprias para ganhar/perder e reabrir.

**2. Colaboradores.** Negócio e cliente aceitam colaboradores, que entram no escopo "próprios/equipe"
para ver, editar e excluir. Contatos seguem os colaboradores do cliente.

**3. Funil.**
- Funil visível só para usuários, equipes ou perfis escolhidos (lista vazia = todos; admin sempre vê).
  Responsável e colaboradores continuam vendo o negócio.
- "Ganhar só na última etapa" aparece como pendência no modal de ganhar.
- Remanejamento por funil (todos, nenhum ou lista), tela "Mover para outro funil" no negócio e
  permissão de perfil "Remanejar para outro funil".
- Motivos de perda com "Vale para os funis".

**4. Tipos de atividade.** Cadastro por empresa (nome, ícone, cor, ordem, padrão) no lugar do enum fixo.
Usado no formulário, filtros, calendário, painel, linha do tempo, relatórios e na ação "Criar tarefa".
Exclusão bloqueada para o padrão e para tipo em uso. A migração converteu os dados existentes
(conferida numa cópia do banco de desenvolvimento).

**5a. MultiLista e referência.** Tipo "Lista de múltipla escolha" (várias opções; as listas antigas marcadas como
múltiplas foram convertidas com o valor já escolhido) e tipo "Referência a cadastro" (cliente, contato, negócio,
produto ou usuário, com busca no cadastro e o nome exibido). O servidor confere as opções e se o registro apontado
é da empresa. Fórmulas recebem a lista de nomes da MultiLista e o id da referência; a integração recebe os nomes.

**5b. Obrigatório aplicado e permissão por campo.** Cada campo tem "Quem pode ver", "Quem pode editar" e
"Obrigatório para", com usuários, equipes e perfis (vazio = todos; administrador sempre vê e edita). O servidor aplica
as três regras nos campos personalizados (o valor nem sai para quem não vê) e, nos campos do sistema, editar e
obrigatório. O obrigatório vale também para campos que a tela não enviou e, nos do sistema, ao criar e ao apagar o
valor (registro antigo sem o valor continua editável). O formulário de cadastro confere antes de gravar.
A rota crua `odata/Campos@Valores`, que gravava sem nenhuma validação, ficou só para o administrador.

**6. Formulários nas telas e por funil.** Cada funil escolhe o formulário da aba Dados dos seus negócios e um
formulário rápido, cujos campos aparecem no "Novo negócio" além de título, cliente, valor e etapa (com obrigatório do
formulário e do servidor). A aba Dados segue o formulário: campos personalizados na seção e com o rótulo definidos,
campo oculto no formulário some, largura em colunas. Toda empresa tem "Negócios" (padrão) e "Negócios (mini)". O servidor
garante um formulário padrão por entidade, nome único e não deixa excluir formulário em uso num funil.
Cadastros de contato, produto, atividade e proposta mostram, além dos campos fixos da tela, os campos do formulário padrão (do sistema e personalizados), com obrigatório do formulário e do servidor, ocultar e bloquear. Toda empresa ganhou o formulário "Propostas" (título, validade, observações).

**7. Fórmulas, regras de campo e checklist com campos.** Fórmulas JavaScript isoladas no servidor (Jint): valor calculado
gravado ao salvar, e regras de ocultar, obrigar e bloquear avaliadas na aba Dados e na gravação.
Regras de campo pelo valor de outro campo (ex.: "quando Segmento for igual a Indústria, esconder Detalhe do varejo"): mostrar, esconder, tornar obrigatório ou opcional, bloquear e liberar a edição. Ficam no editor do campo, entram no mesmo estado das fórmulas e valem na tela e no servidor; o obrigatório e o oculto já consideram os valores que estão sendo gravados. "Definir valor" não foi feito: a fórmula de cálculo cobre o caso.
Checklist: cada item pode ser ligado a um campo do negócio. O item conclui sozinho quando o campo é preenchido, não se marca à mão, e conta para avançar de etapa, ganhar e o progresso no funil. Se o campo for excluído, o item volta a ser marcado à mão.

**8. Listas de preço, abas compartilhadas e meta.** Negócio sem moeda passa a contar na moeda padrão (a meta marcava R$ 0 realizado).
Listas de preço ganharam entrada em Configurações (Propostas e vendas), além da aba em Produtos; a lista padrão vigente sugere o preço do produto no negócio. Ganharam testes de integração (padrão único, vigência, item repetido, cópia dos preços base, vendedor só consulta).
Abas das grades: compartilhadas com usuários e equipes (sem ninguém escolhido, todos veem) e opção "só eu posso alterar ou excluir". O servidor aplica tudo: quem não está no compartilhamento não vê a aba, quem só vê não altera aba travada, e só o dono e o administrador mudam o compartilhamento. Antes isso era gravado e ignorado, e qualquer um editava qualquer aba.

**9. Aprovação de negócio (parte).** As regras de aprovação (Configurações → Fluxos de aprovação) passam a valer também para negócio: o administrador escolhe "Vale para: Negócio" e filtra por valor, cliente, responsável, funil, produto e moeda, com E/OU e níveis de aprovadores. O negócio que se enquadra só pode ser ganho depois de aprovado: o modal de ganhar mostra a pendência, com a mensagem da regra, e o botão "Solicitar aprovação". Os aprovadores decidem na caixa de Aprovações (o cartão mostra o negócio e leva até ele). Mudar valor, cliente, responsável, funil, moeda ou produtos reabre a aprovação; a situação da aprovação não muda por edição. O motor, antes preso à proposta, foi generalizado e ganhou testes de integração, que não existiam, também para a proposta. O histórico de aprovação de um registro agora só responde para quem enxerga o registro.

**11. Ações de automação auditadas (parte).** A auditoria mostrou ações que gravavam direto no banco, sem as regras: mover etapa e alterar status ignoravam o funil e o checklist e não disparavam eventos; editar dados mudava status, etapa e motivo de perda do negócio sem regra e não aceitava campo personalizado; perder com motivo e adicionar colaborador não existiam; criar tarefa não tinha responsável; a proteção contra cascata não funcionava. Agora: mover etapa, alterar status (ganho e perda pelas ações próprias) e as novas ações Ganhar negócio, Perder negócio (com motivo, exigido se o funil pedir), Adicionar colaborador e Alterar responsável passam pelas regras do sistema e disparam os eventos; editar dados grava campos personalizados e, no negócio, vale pelas regras do funil (status e motivo só pelas ações próprias); criar tarefa tem descrição e responsável (padrão: o do registro) e se liga ao cliente do negócio, contato ou proposta; concluir tarefa também conclui as tarefas abertas de um negócio ou cliente. As ações de uma automação rodam juntas (se uma falha, nada fica pela metade e a nova tentativa não duplica tarefa); recusa por regra fica registrada na execução e não é repetida. Eventos gerados por automação levam a origem (vale o "impedir cascata"), a automação não dispara a si mesma e a cadeia para no terceiro nível. Falta a ação de e-mail: o sistema ainda não tem envio de e-mail.

---

## Trabalho transversal: testes automatizados

Pedido para não lançar sem cobertura. Tudo roda localmente (CI no GitLab fica para depois).

| Camada | Ferramenta | Testes hoje | Commits |
|---|---|---|---|
| Integração da API (PostgreSQL real) | xUnit + WebApplicationFactory | 694 | `d808010`, `1aaaf73` |
| Unitários do front | Vitest | 121 | `b3e5a86` |
| Ponta a ponta (telas) | Playwright, build de produção | 89 | `b3e5a86`, `554519a`, `a827421` |

Telas cobertas: login, negócios, funis e formulários por funil, campos personalizados, clientes, atividades e tipos, propostas (com link público), cadastros seguindo o formulário, regras de campo e checklist com campos, abas compartilhadas, listas de preço em Configurações, aprovação de negócio, ações de automação,
automações, produtos e listas de preço, relatórios, configurações e permissões.

Correções que os testes revelaram: isolamento entre empresas nas chaves estrangeiras, índice de campo por
empresa, sanitização de texto, cache de permissões, escape nos filtros, tempo limite das requisições,
recarga do roteador, `.trim()` em números (automações e listas de preço), navegação de "Nova proposta",
acessibilidade e botões conforme a permissão.

---

## Lote de paridade de 20/12/2026 (commit `d030a4e`)

Feito em paralelo por 5 frentes, cada uma num worktree com banco de testes próprio, e integrado na branch.

- **Segurança (6.4, 6.5).** Configurações > Usuários > Segurança: tamanho mínimo, maiúscula, minúscula, número e
  símbolo, validade com aviso ("Sua senha vence em N dias") e histórico das últimas N. Vale em todos os caminhos que
  gravam senha (`SenhaServico`). Senha vencida ou MFA exigido e não configurado: o login funciona, mas o servidor
  responde 403 a tudo, menos à troca de senha ou à configuração do MFA. MFA por aplicativo (TOTP, RFC 6238) em
  Minha conta, com 10 códigos de recuperação, bloqueio de 15 min após 5 erros, "Exigir de todos" e "Redefinir MFA"
  pelo admin. O padrão mantém o comportamento anterior.
- **E-mail (5.2, 4.3, 4.4, 4.5).** A ação "Enviar e-mail" executa: destinatário (responsável, cliente, contato,
  usuário ou e-mails fixos), cópia, assunto e corpo com as variáveis dos modelos. O e-mail sai só depois do commit
  das ações; a nova tentativa não reenvia. Regras de aprovação avisam os aprovadores por e-mail (e, se marcado,
  quem pediu), aceitam variáveis na mensagem e podem ser duplicadas.
- **Funil (1.7, 1.12, 1.14, 1.17, 1.25).** Pode ganhar, pode perder, pode gerar propostas, visualizações Kanban/Tabela.
  Atalho "Configurar automações" em cada etapa. `Negocio.EtapaDesde` mostra "N dias na etapa" e o prazo vencido;
  o gatilho "Vencido" dispara uma vez por entrada na etapa (varredura a cada 10 min).
- **Campos (2.11, 2.17, 2.18, 2.19, 2.23).** Máscara aplicada ao digitar e validada no servidor, "Valor único",
  dica e largura em todos os formulários, booleano como interruptor.
- **Conta (6.2, 3.10, 3.8).** Fuso horário da conta em Dados da empresa (o "Periodicamente" passou a usar o fuso da
  conta; a migração converteu os horários gravados em UTC). Transferir carteira ao inativar usuário. Permissões
  gerais do perfil: exportar, importar, ver atividades de todos, configurar marcadores, criar abas e alterar colunas.

## Lote 2 da Fase 2, 20/12/2026 (commit `b4b1a82`)

Mesmo formato: 5 frentes em worktrees, integradas na branch, com smoke no navegador das telas novas.

- **Mesclagem e duplicados (11.5, 1.15, 3.7).** "Mesclar com…" no detalhe de cliente e negócio e no contato:
  comparação lado a lado, escolha do valor campo a campo e, numa transação, os vínculos do que sai passam para o
  que fica (contatos, negócios, atividades, propostas, etiquetas, colaboradores, valores, aprovações, histórico
  de automação). O que sai é inativado; a chave externa dele continua apontando para o que fica, para a
  integração não recriar. Permissão "Mesclar" por entidade (padrão igual a "Excluir") e opção no funil.
  Configurações > Gestão de dados > Duplicados agrupa clientes e contatos por CNPJ/CPF, nome, e-mail e telefone.
- **Formulários externos (11.2).** Configurações > Formulários externos: campos de Cliente, Contato e Negócio,
  funil e etapa, responsável fixo ou rodízio, etiqueta, duplicados, agradecimento ou redirecionamento, link e
  iframe, envios recentes. Página pública `/f/{token}` sem login; o servidor valida tudo, limita por IP e por
  formulário e tem honeypot. Os registros criados disparam as automações "Criado".
- **Campos avançados (2.8, 2.10, 2.13, 2.16, 2.20).** Tipo Anexo (arquivos em `Arquivos:Pasta`), vários valores
  no mesmo campo, listas de opções compartilhadas, limitar itens por condição ou fórmula, seção do formulário
  com "Visível para".
- **Automações, marcadores e interações (5.3, 5.4, 7.3, 7.4).** Condição por fórmula no filtro, gatilhos
  "Etiqueta adicionada/removida", etiqueta com descrição e "Vale para", tipos de interação configuráveis.
- **Metas e status por funil (9.5, 1.10).** Meta personalizada (entidade, contagem/soma/média, campo de data,
  filtros, cor) calculada no banco e no fuso da conta. Status de andamento por funil, com padrão.

Na integração: o formulário externo passou a aplicar a etiqueta pelo mesmo caminho da tela (confere o "Vale
para" e emite "Etiqueta adicionada"), e o cartão de status do editor de funil usava uma rota inexistente.

## Lote 3, 20/12/2026 (commit `8f9a484`): Fase 2 concluída

- **Produtos (8.3, 8.4, 2.21).** Kits com partes em grupos ("apenas um" e opcionais); ao adicionar ao negócio ou à
  proposta, escolhe as partes; preço do kit ou soma das partes pela lista de preço; partes no documento; ciclos
  recusados. Campo de produto que vale só para alguns grupos; referência a produto limitada a grupos; campo de
  produto como filtro na lista e na busca de produtos.
- **Permissões e módulos (3.6, 3.9, 6.7).** Opção do perfil para o escopo Equipe incluir clientes e contatos de
  negócios da equipe. Módulos por perfil e por empresa (Atividades, Propostas, Pedidos, Produtos, Metas,
  Relatórios, Aprovações, Ast): somem do menu e das telas e o servidor responde 403.
- **Modelos (9.2).** Modelo por tipo (Proposta, Documento), com padrão por tipo; formulário de proposta por modelo,
  com os obrigatórios aplicados no servidor.
- **Funil (1.21, 1.22, 1.23).** Nome da unidade (singular, plural, gênero), ícone, cor e texto e cor dos botões de
  ganhar e perder por funil. A visão Tabela agora filtra pelo funil selecionado ("Todos os funis" opcional).
- **Pendências técnicas.** Logout revoga a sessão atual; MFA com QR code (gerado no servidor, QRCoder); anexo
  obrigatório exigido pelo servidor e enviado logo após criar o registro; "Registrar interação" à mão no
  histórico de cliente, contato e negócio.

## Aceite do cliente e revisão da cobertura, 21/12/2026 (commit `f7012b5`)

Roteiro de homologação em `docs/aceite/` (comece por `00-indice.md`): 5 documentos, **174 cenários** com passos,
resultado esperado e o teste que cobre cada um, mais 18 decisões que o cliente precisa tomar. A revisão acrescentou
97 testes de integração, 35 de vitest e 15 e2e, e corrigiu 4 defeitos: webhook de entrada de Integrações sem
empresa, gatilho errado em "Automações em execução", pedido gerado a partir de Documento e revisões simultâneas da
mesma proposta. Resultado: backend 1.090, vitest 217, e2e 104.

## Lote 4, 20/12/2026 (commit `64f0bf0`): Fase 3

Login pela Microsoft (SSO) ficou fora por decisão do cliente.

- **Assinatura eletrônica (9.3).** Configurações > Integrações > Assinatura eletrônica: Clicksign ou D4Sign,
  ambiente de teste ou produção, credenciais cifradas. Na proposta, "Enviar para assinatura" com signatários e
  situação de cada um; webhook com HMAC e consulta a cada 10 min. Todos assinaram: proposta aceita pelo mesmo
  caminho do link e PDF assinado guardado. Os adaptadores foram testados só com HTTP falso.
- **Integrações prontas (11.4, 11.3).** RD Station por webhook (lead vira cliente, contato e negócio, com
  mapeamento e sem duplicar); chaves de API (`X-Api-Key`) e REST hooks assinados para Zapier, Make e n8n; agenda
  `.ics` pessoal para Google e Outlook e "Adicionar à agenda" na atividade; dedup por usuário de integração.
- **Conta (6.8, 6.3, 3.12, 6.9).** Aparência (logo, favicon, cores, nome do sistema) no app, nas páginas
  públicas e nos e-mails; idioma e país da conta para formatos e telefone; acesso do suporte liberado pelo admin,
  temporário e auditado; cópia oculta e registro dos e-mails enviados.
- **Campos (2.15, 2.22, 2.24, 3.11).** Tipos Duração, Cor, Data relativa, Consentimento e Assinatura; LGPD
  (marca de dado pessoal, exportar e anonimizar); título do campo em inglês e espanhol; campos em usuário e equipe.
- **Funil e kanban (1.16, 1.18, 1.24, 10.3).** Destaque de negócios com novidades; usuário de automação; janela do
  item ao adicionar produto e proposta em tela cheia; campos do card configuráveis.

Na integração: o snapshot do EF foi regenerado a partir do modelo (sem migração extra), o título traduzido dos
campos passou a ler o idioma da conta e a auditoria mascarada (LGPD) ganhou a coluna nova `NegocioId` (sem ela, a
consulta de quem não é administrador dava erro 500).

Ainda falta: o que depende de Pedidos (pausado), tipo acumulador (2.14), gatilho "Campo alterado" (5.1), ação
WhatsApp e cadência (5.5), interface em outros idiomas (6.3) e ambiente de testes (11.6).

## Propostas (trilha separada)

Plano e andamento em `docs/propostas-plano.md`; guia de uso em `docs/propostas-guia.md`; revisão de usabilidade (com
capturas) em `docs/revisao-ux-propostas.md`. P1 (tipo, código com prefixo, destinatário, modelo e duplicar), P2 (revisões), P3 (documento gerado do modelo), P4 (PDF pelo Chromium), P5a (envio por e-mail/WhatsApp e rastreio), P5b (assinatura no aceite e vencimento) e P6 (modelos por equipe e funil) concluídas: trilha de propostas completa.

## Pendências conhecidas

- Importação ainda não respeita as regras de remanejamento do funil (a automação "Mover etapa" já respeita).
- Condição de automação sobre o tipo da atividade pede o id do tipo (sem lista).
- Importação de planilha e integrações gravam campos personalizados sem as regras de obrigatório e permissão por campo.
- No cadastro de um registro novo, as fórmulas condicionais (ocultar/obrigar/bloquear) só passam a valer depois de salvo.
- Obrigatório marcado no formulário (não no campo) é conferido só na tela.
- `npm audit` do front aponta vulnerabilidades em vite, vue e monaco.
- Produção: definir `DataProtection:Pasta` (persistente); sem isso, o segredo do MFA se perde a cada publicação.
- Ligar a validade da senha vence na hora as contas antigas (a data da senha é a de criação da conta).
- "Valor único" é checado na aplicação, sem índice no banco; no cliente novo, o valor é gravado depois do cadastro.
- O bloqueio de exportação depende do cabeçalho `X-Exportacao` enviado pela tela (o CSV é montado no navegador).
- E-mail da automação pode se perder se o processo cair entre o commit e o envio.
- Produção: definir `Arquivos:Pasta` (persistente, com backup) e aceitar corpo de até 26 MB no proxy; arquivos de
  campos ou registros excluídos não são apagados do disco.
- No cadastro novo, se o envio de um anexo falhar, o registro fica salvo sem o arquivo (a tela avisa).
- Formulário externo em iframe: a hospedagem do front não pode mandar `X-Frame-Options: DENY` em `/f/*`.
  Cliente ou contato reaproveitado pelo formulário não é atualizado.
- A lista de ícones permitidos do funil existe no servidor e no front; precisam ficar iguais.
- A varredura de duplicados fica em Configurações (só admin); o "Mesclar com…" vale para quem tem a permissão.
  Mesclar dispara "Removido" no registro que sai.
- Filtro de itens de campo lê até 1.000 candidatos por busca.
- Assinatura eletrônica: conferir os formatos de webhook e de status com uma conta real da Clicksign e da D4Sign.
- RD Station: conferir o payload real de conversão (`RdStationPayload.cs`).
- Produção: `Suporte:ChavePlataforma` (24+ caracteres) para o acesso do suporte; `App:UrlPublica` para a logo nos
  e-mails e o webhook da D4Sign.
- A logo enviada não entra nos PDFs (eles usam a URL da logo). Login continua sem marca (não há subdomínio).
- REST hooks entregam todos os registros da empresa; só quem vê a entidade com escopo "Todos" pode assinar.
- Auditoria (desde a versão inicial): alterar o cadastro de um campo grava o registro com a entidade do campo
  (ex.: Cliente) e o id do campo, então o histórico do registro com o mesmo id mostra essa alteração. A correção
  pede um valor próprio para Campo em `EntidadeAlvo`.

Revisão de UX das demais telas (Resumo, Negócios, Clientes, Contatos, Atividades, Pedidos, Produtos, Aprovações,
Metas, Relatórios e Configurações), com capturas: `docs/revisao-ux-geral.md`.
