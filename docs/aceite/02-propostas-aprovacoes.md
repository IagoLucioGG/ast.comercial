# Aceite: propostas, aprovações e assinatura eletrônica

Documento de aceite da área **Propostas e documentos**, **Aprovações** e **Assinatura eletrônica** do AST Comercial.
Prefixo dos cenários: `PRO`. Escrito em 21/12/2026, a partir do código da branch `wt/email` (base `d7f573f`).

Leitores: o gestor comercial do cliente (seções 1, 4 e 7) e o time técnico (seções 2, 3, 5 e 6).

Fontes conferidas contra o código: `docs/propostas-plano.md`, `docs/propostas-guia.md`, `docs/resumo-fases.md`,
`docs/paridade-configuracao-ploomes.md`, `docs/revisao-ux-propostas.md`, `docs/revisao-ux-geral.md`. Onde o texto
desses documentos não bate com o código, a seção 7 descreve o comportamento real.

---

## 1. Visão geral

A proposta é o documento comercial que o vendedor monta a partir de um negócio (ou sem negócio), envia ao cliente e
acompanha até a resposta. Ela tem **tipo** (Proposta ou Documento, como contrato e termo), **código** com prefixo e
revisão (`PRO-252-1`), itens, parcelas, condições, **documento gerado de um modelo** em HTML com campos, **PDF**,
**envio** por e-mail, WhatsApp ou link, **rastreio de abertura** e um **link público** onde o cliente aceita (com
assinatura desenhada) ou recusa.

As **regras de aprovação** decidem quando uma proposta (por exemplo, desconto acima de 10%) ou um negócio (por exemplo,
valor acima de R$ 50 mil) precisa do aval de um ou mais níveis de aprovadores antes de ser enviada ou ganha. A tela
**Aprovações** reúne o que está pendente para o usuário, o que ele pediu e o histórico.

A **assinatura eletrônica** envia o PDF da proposta para assinar pela Clicksign ou pela D4Sign, acompanha cada
signatário e, quando todos assinam, aceita a proposta e guarda o PDF assinado.

---

## 2. O que foi entregue

Mapa de onde fica cada coisa na tela:

| Onde | Caminho |
|---|---|
| Lista e detalhe de propostas | menu lateral **Propostas** |
| Propostas de um negócio ou cliente | detalhe do negócio ou do cliente, aba **Propostas** |
| Tela Aprovações | menu lateral **Aprovações** |
| Modelos de documento | **Configurações > Propostas e vendas > Modelos de documento** |
| Numeração de propostas | **Configurações > Propostas e vendas > Numeração de propostas** |
| Regras de aprovação | **Configurações > Propostas e vendas > Fluxos de aprovação** |
| Listas de preço | **Configurações > Propostas e vendas > Listas de preço** |
| Assinatura eletrônica | **Configurações > Integrações > Integrações e aplicativos**, seção **Assinatura eletrônica** |
| "Permitir gerar propostas" e "Abrir propostas em tela cheia" | **Configurações > Geral > Funis**, editor do funil |

Permissões gerais: ver, criar e editar propostas seguem a matriz do perfil (entidade **Proposta**) e o módulo
**Propostas**. As ações de aprovação (`SolicitarAprovacao`, `Aprovar`, `Rejeitar`) pertencem ao módulo **Aprovações**.
Numeração, modelos de documento (rotas `api/modelos-documento`), regras de aprovação e configuração da assinatura
eletrônica são **só do administrador** para criar e alterar.

### 2.1 Propostas (trilha P1 a P6)

**Tipo e criação (P1).** Propostas > **Novo** abre o modal **Nova proposta**: Tipo (**Proposta comercial** ou
**Documento (contrato, termo...)**), **Título \***, **Cliente \***, **Negócio (opcional)**, **Destinatário (contato)**
e **Modelo de documento (opcional)**. O botão é **Criar e abrir**. O tipo não muda depois. Documento não gera pedido.
O negócio é opcional; se informado, precisa ser do mesmo cliente (o negócio preenche o cliente). Trocar o cliente
limpa o destinatário.

**Código e numeração (P1).** `PREFIXO-NÚMERO-REVISÃO` (`PRO-252-1`, `DOC-7-1`). O número é sequencial por empresa e
por tipo, alocado no servidor (duas criações ao mesmo tempo nunca repetem). O número pode ser editado à mão; repetir um
já existente responde 409 `Já existe PRO-252-1.`; um número menor ou igual a zero responde 422. Tipo, prefixo e
revisão não mudam por edição. O prefixo fica gravado em cada proposta: trocar o prefixo vale só para as próximas.
Padrões: `PRO` e `DOC`.

**Duplicar (P1).** Menu **Mais > Duplicar** (também em revisão antiga). Copia condições, itens (com partes de kit),
seções, parcelas, documento e campos personalizados, com número novo, revisão 1, sem aprovação e sem link. Aceita
mandar a cópia a outro negócio pela API.

**Revisões (P2).** Botão **Revisar** cria a próxima revisão (`PRO-252-1` para `PRO-252-2`) com o mesmo número e o mesmo
conteúdo. Só a última revisão vale. A anterior fica **só para consulta**: o servidor recusa com 422 editar, mexer em
itens, seções, parcelas e campos, recalcular, compartilhar, aprovar, gerar pedido, revisar e excluir
(`PRO-252-1 é uma revisão antiga e não pode ser alterada. Use a revisão atual, PRO-252-2.`). Duplicar é permitido.
A aprovação em andamento da revisão anterior é cancelada. Excluir a revisão atual devolve a vez para a anterior.
Depois que há revisões, o número não muda mais. A aba **Revisões** lista código, data, responsável, valor, aprovação e
resposta; **Comparar revisões** mostra condições, itens (incluídos, removidos, alterados) e parcelas que mudaram.
Listas, relatórios, metas e busca contam só a revisão atual.

**Itens e pagamento.** Aba **Itens e pagamento**: itens (produto ou descrição, **Qtd.**, **Preço**, **Desc. %** de 0
a 100, **Total**), **Adicionar item**, **Remover item**, totais (**Subtotal**, **Desconto**, **Frete**, **Total**) e
**Parcelas** (**Nº**, **Vencimento**, **Valor**, **Descrição**). O total é calculado na hora no navegador e conferido
pelo servidor (soma dos itens menos desconto geral mais frete, nunca negativo). Aba **Resumo / Condições**: desconto
geral, frete, modalidade do frete, forma de pagamento, nº de parcelas, prazo de entrega, validade, destinatário,
observações e campos personalizados (botão **Salvar condições**). A **moeda** da proposta define o símbolo nos valores e
no documento. **Itens com kit**: o item mostra as partes escolhidas; o lápis (**Trocar as partes de ...**) abre o modal
**Partes de {produto}** (grupos "apenas um" em rádio, partes opcionais com a etiqueta "opcional", botão **Confirmar**).
As partes seguem para o documento e para a revisão e a cópia.

**Documento gerado do modelo (P3).** Aba **Documento**: escolha do modelo (**Padrão (do funil ou da empresa)**),
**Pré-visualização** (monta com o modelo escolhido, mostra avisos de campo inexistente e condição com erro, não grava),
**Gerar e salvar** (grava na proposta; o cliente vê esse documento), **Documento salvo** e aviso de "desatualizado"
quando a proposta mudou. O motor entende `<field path=...>`, `<field>[Proposta.Data]</field>` (HTML da Ploomes) e
`$proposta.Campo|formato`, repetição (`data-each="itens|blocos|parcelas"`) e condição (`data-if`). Formatos: moeda,
extenso, data, data e hora, número, decimal, percentual, maiúsculas, minúsculas. Scripts, iframes, formulários,
eventos `on*` e links `javascript:` saem do resultado. Compartilhar gera o documento de novo enquanto o cliente não
respondeu; depois da resposta o documento respondido não muda.

**Editor do modelo (P3, P4, P6).** Configurações > Modelos de documento > **Novo modelo** (ou **Importar Ploomes**,
**Duplicar**, **Excluir**). No editor: seções, abas **Cabeçalho** e **Rodapé**, painel lateral **Campos** (busca e
**Formato ao inserir**) e **Blocos** (**Tabela de itens**, **Itens por bloco**, **Parcelas**, **Valor por extenso**,
**Mostrar só se houver desconto**, **Data de hoje**, **Quebra de página**), botão de configurações com os grupos
**Uso**, **Página** e **Seções**, **Pré-visualizar** e **Baixar PDF de teste**. Sair com alterações pede confirmação.

**PDF (P4).** Chromium no servidor (PuppeteerSharp). A4 com as margens do modelo, cabeçalho e rodapé repetidos em toda
página, "Página N de M" opcional, seção em página nova quando marcado. **Baixar PDF** na aba Documento (equipe) e no
link do cliente. Nome do arquivo `PRO-252-1 - Título.pdf`. Sem navegador no servidor: 503 com o motivo. Imagens e CSS
externos só de endereço público (proteção contra SSRF), máximo de 2 PDFs ao mesmo tempo, 45 s por PDF, cache de 10
minutos pelo conteúdo.

**Envio e rastreio (P5a).** Botão **Enviar** abre **Enviar proposta** com as abas **E-mail**, **WhatsApp** e **Link**.
E-mail: **Para \***, **Cópia**, **Assunto \***, **Mensagem**, **Anexar o PDF da proposta**, **Ver como o cliente
recebe**, botão **Enviar e-mail**. Até 10 destinatários e 10 cópias, endereços validados, quebra de linha no assunto
não vira cabeçalho, mensagem entra como texto. Responder vai para o responsável. WhatsApp: **Celular \*** e mensagem,
botão **Abrir WhatsApp** (abre o `wa.me` com o link). Link: **Gerar e copiar link**. Cada envio tem código próprio no
link (`/p/{chave}?e=...`); cada abertura fica registrada (sem guardar o IP em claro; a mesma visita em 30 minutos conta
uma vez). Aba **Envios** mostra quando, como, para quem, quem enviou, situação e aberturas; e-mail que falhou tem
**Reenviar**. A primeira abertura dispara o gatilho de automação **Proposta visualizada**. **Enviar é compartilhar**:
valem as regras de aprovação e de revisão atual.

**Link público e aceite (P5b).** `/p/{chave}`, sem login. O cliente vê logo, documento, valor e validade, e a barra
fixa com **Baixar PDF**, **Recusar** e **Aceitar proposta**. Aceitar pede **Seu nome \***, **Seu e-mail (opcional)** e
**Sua assinatura \*** (desenhada com mouse ou dedo; **Limpar** refaz), botão **Confirmar aceite**; resultado "Proposta
aceita. Obrigado!". Recusar tem **Motivo (opcional)** e **Confirmar recusa**. O servidor aceita só PNG de até 300 KB e
guarda assinatura, navegador, IP, data e o SHA-256 do documento que o cliente viu. Nada disso muda por PATCH. A
proposta aceita ganha no PDF a página final **Comprovante de aceite** (quem, e-mail, data e hora de Brasília, IP,
navegador, hash e assinatura). Link vencido abre com o aviso "O prazo desta proposta terminou..." e não aceita
resposta; link de revisão antiga avisa que há revisão mais nova e não aceita resposta; resposta repetida mantém a
primeira (409).

**Vencimento (P5b).** Serviço em segundo plano a cada 10 minutos, só revisão atual sem resposta: gatilho **Proposta
vencendo** (3 dias antes da validade) e **Proposta expirada** (depois da validade), cada um uma vez; mudar a validade
rearma o aviso. A tela mostra **Vence hoje**, **Vence amanhã**, **Vence em N dias** (últimos 3 dias) e **Venceu em
dd/mm**.

**Modelos por equipe, funil e tipo (P6, lote 3).** No editor, grupo **Uso**: tipo do modelo (Proposta ou Documento),
**Formulário do modelo**, **Equipes que usam** (nenhuma marcada = todos), **Funis em que pode ser usado** (nenhum =
todos), **Padrão nos funis** e padrão da empresa (um por tipo). Marcar um padrão tira a marca dos outros. O vendedor vê
os modelos sem equipe e os das equipes dele; o administrador vê todos. Vem escolhido o padrão do funil do negócio, senão
o da empresa, senão o primeiro disponível. Escolher modelo fora do alcance ou de outro tipo responde 422. Com
**Formulário do modelo**, a aba Resumo / Condições mostra os campos, as seções e os obrigatórios daquele formulário
(os obrigatórios valem no servidor).

**Funil: "Permitir gerar propostas" e tela cheia.** No editor do funil, **Permitir gerar propostas** (padrão ligado).
Desmarcado, some **Nova proposta** no negócio e o servidor recusa criar proposta ligada a ele com 422
`O funil "X" não permite gerar propostas.` (editar proposta que já existe segue valendo). **Abrir propostas em tela
cheia**: a proposta ocupa a tela sem o menu, com botão **Sair** que volta ao negócio.

**Gerar pedido.** O botão **Gerar pedido** só vale para **Proposta** aprovada ou aceita pelo cliente, uma vez
(`POST /api/pedidos/de-proposta`). O módulo de pedidos está pausado para o cliente final; a regra existe e está testada.

**Listas de preço e propostas.** Nada no código de propostas lê lista de preço (preço do item da proposta é o digitado
ou o do produto). O preço sugerido por lista de preço vale nos **itens do negócio** (e na soma das partes de um kit com
lista). Ver seção 7.

### 2.2 Aprovações

**Regras (Fluxos de aprovação).** Valem para **Proposta** ou **Negócio** (não muda depois de criada). Campos: **Nome**,
**Vale para**, **Tipo** (**Controle de alçada**, **Bloqueio**, **Alerta (não gera solicitação)**), **Ordem de
verificação** (0 a 100000), **Mensagem ao solicitante (opcional)** (até 500 caracteres, aceita variáveis como
`$negocio.Titulo`, `$cliente.Nome`, `$negocio.Valor`, `$proposta.Codigo`), **Fluxo ativo**, **Notificar aprovadores por
e-mail** e **Avisar quem pediu quando for aprovado ou rejeitado**.

- **Condições** (botões **Adicionar grupo**, **E outra condição**): filtros do mesmo grupo são **E**; grupos diferentes
  são **OU**; sem condição, vale para tudo. Para proposta: desconto total (%), maior desconto de um item (%), valor
  total, frete, número de parcelas, responsável, cliente, produto (em qualquer item) e moeda. Para negócio: valor,
  responsável, cliente, funil, produto e moeda. Operadores: é igual a, é diferente de, é maior que, é menor que,
  maior ou igual, menor ou igual, está vazio, não está vazio.
- **Níveis de aprovação** (**Adicionar nível**, **Outro aprovador**): até 10 níveis e 30 aprovadores por nível. O
  aprovador é um **Usuário** ou **Qualquer usuário do perfil** (Administrador, Gerente, Vendedor, Visualizador). Cada
  aprovador tem **Avisar** (recebe o e-mail).
- **Qual regra vale**: entre as ativas do cadastro, a de menor **Ordem** (depois o menor id) que se enquadra e não é
  Alerta. **Alerta** nunca gera solicitação. Hoje **Bloqueio** e **Controle de alçada** se comportam igual.
- **Duplicar** cria a cópia **inativa** ("Cópia de ...") com níveis, aprovadores e opções. **Desativar** (ou excluir pela
  API OData) cancela as solicitações em andamento. **Excluir** só funciona se a regra nunca teve solicitação.

**Decisão.** Aprovam: o usuário listado no nível atual, quem tem o perfil listado, e o **administrador** (fora da
alçada; fica registrado no passo). Quem não é aprovador recebe 403 (`Você não é aprovador do nível N desta
solicitação.`). Rejeitar exige comentário (422 `Informe o motivo da rejeição no comentário.`). Decidir de novo
solicitação concluída responde 422 (`Esta solicitação já foi concluída.`). Cada nível aprovado passa ao próximo; só a
decisão final altera a proposta ou o negócio.

**Proposta.** Ao salvar, se a proposta se enquadra numa regra, nasce **Pendente** e ganha solicitação (nível 1). Pendente
ou **Rejeitada** bloqueia **Compartilhar**, **Enviar** e **Enviar para assinatura** (422 `Esta proposta está aguardando
aprovação e só pode ser compartilhada depois de aprovada.` ou `Esta proposta foi rejeitada na aprovação e não pode ser
compartilhada. Ajuste-a e solicite uma nova aprovação.`). Mudar o que a regra olha (valor, desconto, frete, moeda,
cliente, responsável, parcelas, itens e kits) **reabre** a avaliação, mesmo depois de aprovada ou rejeitada. Revisar
cancela a aprovação da revisão anterior e avalia a nova. A tela da proposta mostra o bloco **Aprovação** (**Solicitar
aprovação**, **Rejeitar**, **Aprovar nível N**, trilha dos níveis) e, sem regra aplicável, **Aprovar** e **Rejeitar**
manuais no menu **Mais**.

**Negócio.** Um negócio que se enquadra numa regra **só pode ser ganho depois de aprovado**. O modal **Ganhar negócio**
mostra a pendência (`Este negócio precisa de aprovação para ser ganho (regra "X"). Solicite a aprovação.` mais a
mensagem da regra) e o botão **Solicitar aprovação**; **Marcar como ganho** fica desabilitado até aprovar. Estados:
aguardando (`Este negócio está aguardando aprovação (nível X de Y).`), rejeitado (`Este negócio foi rejeitado na
aprovação. Ajuste-o e solicite uma nova aprovação.`), aprovado (sem pendência). Mudar valor, cliente, responsável,
funil, moeda ou produtos dos itens **reabre** a aprovação (cancela a solicitação em andamento e zera o status; um novo
pedido é manual). Mudar só o título não reabre. O administrador não pula a regra: ele decide a solicitação, mas o
negócio ainda precisa estar aprovado para ganhar. Negócio não tem botões Aprovar e Rejeitar na própria tela: o
aprovador decide em **Aprovações**.

**E-mails** (falha de envio nunca impede o pedido nem a decisão). Aos **aprovadores marcados** do nível, ao pedir e ao
passar de nível (assunto `Aprovação pendente: {título}`, com cliente, valor, observação, mensagem da regra e link
**Abrir as aprovações**); nunca a quem pediu. A **quem pediu**, só na decisão final (assunto `Aprovação aprovada: ...` ou
`Aprovação rejeitada: ...`, com o comentário), e nunca se quem pediu é quem decidiu. Todo texto sai escapado. O link
usa `App:UrlPublica`; sem ele o e-mail sai sem link.

**Tela Aprovações.** Menu lateral **Aprovações** (some se o módulo estiver desligado). Abas **Pendentes para mim**
(com contador), **Solicitadas por mim** e **Histórico**; botão **Atualizar**; atualização automática a cada 60 segundos
com a aba do navegador visível (e ao voltar para ela), sem atualizar com o modal aberto. Cada solicitação é um cartão
(`Aprovação do negócio Negócio 12` ou `Aprovação da proposta PRO-252-1`) com valor, desconto (proposta), fluxo, quem
pediu, observação, decisão, **Ver níveis**, **Abrir negócio** ou **Abrir proposta** e, só nas pendentes, **Rejeitar** e
**Aprovar** (desabilitados para quem não pode decidir). O modal **Aprovar** ou **Rejeitar** tem **Comentário**;
na rejeição é obrigatório (`Informe o motivo da rejeição.`).

### 2.3 Assinatura eletrônica (Clicksign e D4Sign)

**Configuração** (administrador): seção **Assinatura eletrônica** com **Assinatura eletrônica ligada nesta empresa**,
**Provedor** (Clicksign ou D4Sign), **Ambiente** (**Teste (sandbox)** ou **Produção**), **Token de acesso** (D4Sign:
**tokenAPI**), só D4Sign: **cryptKey** e **Cofre (UUID)** (opcional; sem ele usa o primeiro cofre da conta),
**Segredo do webhook**, **Endereço do webhook** (somente leitura, com **Copiar**) e os botões **Salvar**, **Testar
conexão** e **Remover credenciais**. Token, chave e segredo ficam **cifrados** (ASP.NET Data Protection), nunca voltam
para a tela nem entram no histórico. Trocar de provedor descarta as credenciais do anterior. Para ligar são exigidos:
token; D4Sign também a cryptKey; Clicksign também o segredo do webhook.

**Envio.** Menu **Mais > Enviar para assinatura** (só se a assinatura está ligada e com token). Modal **Enviar para
assinatura**: **Quem assina** (contato do cliente, marcado por padrão se tiver e-mail; responsável da empresa),
**Outros e-mails** (até 8) e **Mensagem aos signatários** (até 1000 caracteres). O servidor atualiza o documento, gera o
PDF, cria o envelope no provedor com os signatários (até 10, sem repetir e-mail) e o prazo (validade da proposta) e
guarda o vínculo. Só uma proposta ainda **aguardando resposta**, **revisão atual** e **liberada pela aprovação** vai para
assinatura; só um envio em andamento por vez. Falha do provedor não deixa vínculo (502).

**Acompanhamento.** Aba **Assinatura** (e selo `Assinatura: ...` no cabeçalho): situação do envio e **por signatário**
(Aguardando, Assinado, Recusado, Expirado, Cancelado), "N de M assinaram", **Atualizar situação**, **Cancelar envio**
(confirma no provedor), **Enviar de novo para assinatura** e **Baixar PDF assinado** (mesma permissão de ver a
proposta, só da própria empresa).

**Conclusão.** O provedor avisa por **webhook** público (`POST /api/publico/assinatura/{clicksign|d4sign}`, validado por
**HMAC-SHA256** no cabeçalho `Content-Hmac`, comparação em tempo constante; corpo até 256 KB) e, de reserva, o servidor
**consulta** os envios pendentes a cada 10 minutos (até 200 por ciclo). O webhook só diz "mudou"; o estado vem sempre da
consulta ao provedor. Quando **todos assinam**: baixa e guarda o PDF assinado e **aceita a proposta** (mesmo caminho do
aceite no link, origem "Assinatura eletrônica (Clicksign)"), disparando o gatilho "Proposta aprovada". **Recusa** no
provedor recusa a proposta com o motivo. **Cancelado ou expirado** no provedor não altera a resposta da proposta. Aviso
repetido ou simultâneo, e consulta periódica ao mesmo tempo, aplicam uma vez só. Proposta já aceita pelo link: o envelope
conclui e guarda o PDF, sem aceitar de novo.

**Diferenças entre os provedores.**

| | Clicksign (API v3) | D4Sign (API v1) |
|---|---|---|
| Credenciais | access token (cabeçalho `Authorization`, sem `Bearer`) | `tokenAPI` + `cryptKey` na consulta; cofre opcional |
| Segredo do webhook | **obrigatório** para ligar | opcional (sem ele usa a `cryptKey`) |
| O que o HMAC cobre | o **corpo** da requisição | o **UUID** do documento |
| Cadastro do webhook | manual, no painel do provedor | o sistema registra por documento no envio, **se** `App:UrlPublica` existir |
| Recusa de signatário | detectada (por eventos) | **não detectada** (o adaptador nunca devolve Recusado nem Expirado) |
| Cancelar | `PATCH status=canceled` | `POST /cancel` |

### 2.4 Limites conhecidos

- A D4Sign não informa recusa: o envelope fica "Aguardando" até concluir ou ser cancelado.
- Nenhum adaptador foi testado contra conta real; todos os formatos de resposta são hipóteses do desenvolvedor, marcados
  `CONFERIR` no código. Os testes usam provedor falso e HTTP simulado.
- O envio para assinatura não tem trava no banco contra dois cliques simultâneos (a checagem é por consulta, não por
  índice único).
- DocuSign não foi implementado (exige OAuth com chave RSA).
- Aceitar pela API pública sem assinatura desenhada é aceito pelo servidor; a obrigatoriedade da assinatura está só na
  tela do link.
- Atrás de balanceador, o IP gravado no aceite só é o real com os cabeçalhos encaminhados configurados.

---

## 3. Configuração necessária em produção

| Chave / item | Para quê |
|---|---|
| `App:UrlPublica` | Endereço público do sistema: link nos e-mails de proposta e de aprovação, endereço do webhook mostrado na tela e URL registrada pela D4Sign. Tem de ser **HTTPS e alcançável pelo provedor** (não `localhost`). |
| `Email:Smtp:Host`, `Porta`, `Seguranca`, `Usuario`, `Senha`; `Email:Remetente`, `Email:RemetenteNome` | Envio de e-mail (produção: Amazon SES, porta 587, StartTls). Sem isso o envio da proposta responde 503. |
| Chromium no servidor (`Pdf:Chromium` ou variável `AST_CHROMIUM`; no Linux o pacote `chromium`) | PDF da proposta, PDF de teste, comprovante e PDF enviado para assinatura. Sem ele: 503. |
| `DataProtection:Pasta` (persistente) | Sem ela, token, chave e segredo da assinatura eletrônica (e o MFA) se perdem a cada publicação. |
| `Arquivos:Pasta` (persistente, com backup) e proxy aceitando corpo de ~26 MB | Guarda o PDF assinado e as assinaturas desenhadas. |
| Cabeçalhos encaminhados (balanceador) | Gravar o IP real do cliente no aceite e no limite de taxa do link público. |
| Saída HTTPS liberada para `app.clicksign.com`, `sandbox.clicksign.com`, `secure.d4sign.com.br`, `sandbox.d4sign.com.br` e os hosts de download | Assinatura eletrônica. |
| Proxy repassando o corpo e o cabeçalho `Content-Hmac` sem alterar | Validação do webhook (limite de 256 KB). |

Contas externas: uma conta (de teste primeiro) na Clicksign e/ou na D4Sign (seção 4, PRO-29 a PRO-33).

---

## 4. Roteiro de aceite do cliente

Convenções. Logins de demonstração: administrador `admin@astcomercial.com` / `admin123`; vendedores
`carlos@astcomercial.com`, `wania@astcomercial.com`, `rafael@astcomercial.com` e `juliana@astcomercial.com` /
`Demo@2026!`. Onde o cenário diz "o link do cliente", abra o endereço `/p/...` numa **janela anônima**, sem login.
Nomes de testes automatizados abaixo são os métodos de teste (C#) ou os títulos dos testes (vitest e Playwright).
Siglas: **INT** = integração (`tests/AST.Comercial.Tests/Integracao`), **VIT** = vitest, **E2E** = Playwright
(`AST.Comercial.Web/e2e`).

> Dica de condução: faça os cenários PRO-01 a PRO-21 na ordem com **uma** proposta de ponta a ponta; os de aprovação
> (PRO-22 a PRO-28) com cliente e regra próprios, para a regra não pegar as outras propostas; e os de assinatura
> (PRO-29 a PRO-33) por último, porque precisam de conta no provedor.

### Propostas e documentos

#### PRO-01 Criar proposta comercial
- **Objetivo:** criar uma proposta com código automático.
- **Pré-condições:** administrador ou vendedor com permissão de criar proposta; um cliente cadastrado.
- **Passos:**
  1. No menu lateral, clique em **Propostas** e depois em **Novo**.
  2. Deixe **Tipo** em **Proposta comercial**. Clique em **Criar e abrir** sem preencher nada.
  3. Digite **Título \*** e escolha o **Cliente \*** (campo **Buscar cliente**). Deixe **Negócio (opcional)** vazio.
  4. Clique em **Criar e abrir**.
- **Resultado esperado:** no passo 2 aparecem `Informe o título.` e `Selecione o cliente.`. No passo 4 abre a proposta
  com o código `PRO-{n}-1` no cabeçalho e o aviso "Proposta criada.". A proposta aparece em **Propostas**, coluna
  **Código**. Repetindo com um **Negócio** de outro cliente, o servidor recusa.
- **Cobertura automatizada:** E2E `propostas.e2e.ts` > "modal exige título e cliente"; INT
  `PropostasBaseTests.Servidor_numera_em_sequencia_por_tipo_com_prefixo`,
  `PropostasBaseTests.Destinatario_precisa_ser_do_cliente_e_cliente_vem_do_negocio`,
  `AceitePropostasTests.Proposta_pode_nascer_sem_negocio_e_ganha_codigo_e_cliente` (novo).

#### PRO-02 Criar documento (contrato) com destinatário
- **Objetivo:** criar um Documento, com numeração própria, e escolher o contato destinatário.
- **Pré-condições:** cliente com ao menos um contato.
- **Passos:**
  1. Propostas > **Novo**. Em **Tipo**, escolha **Documento (contrato, termo...)**.
  2. Preencha o título, escolha o cliente e, em **Destinatário (contato)**, escolha um contato.
  3. Clique em **Criar e abrir**.
- **Resultado esperado:** o cabeçalho mostra `DOC-{n}-1 · Documento`; o toast é "Documento criado."; o botão **Gerar
  pedido** não aparece. Trocar o cliente da proposta limpa o destinatário. O número do documento é independente do das
  propostas.
- **Cobertura automatizada:** E2E `propostas-codigo.e2e.ts` > "cria documento com destinatário e mostra o código";
  INT `PropostasBaseTests.Servidor_numera_em_sequencia_por_tipo_com_prefixo`.

#### PRO-03 Numeração: prefixo, próximo número e número repetido
- **Objetivo:** o administrador controla a numeração; ninguém repete código.
- **Pré-condições:** administrador; um vendedor para a recusa.
- **Passos:**
  1. Configurações > Propostas e vendas > **Numeração de propostas**. Em **Documentos**, mude **Prefixo** para `CTR` e
     clique em **Salvar** (toast "Numeração salva.").
  2. Crie um novo documento (PRO-02): o código começa com `CTR-`. Os documentos antigos mantêm `DOC-`.
  3. Numa proposta, altere o número para um já usado por outra proposta do mesmo tipo.
  4. Entre como vendedor e tente abrir a numeração (`/admin/numeracao-propostas`).
- **Resultado esperado:** passo 2 como descrito; passo 3 recusado com `Já existe PRO-{n}-1.` (409); passo 4: o vendedor
  não vê Configurações. Criar 8 propostas ao mesmo tempo nunca repete o número.
- **Cobertura automatizada:** E2E `propostas-codigo.e2e.ts` > "admin muda o prefixo de documentos em Configurações";
  INT `PropostasBaseTests.Numero_editado_e_unico_e_puxa_a_sequencia_e_tipo_prefixo_revisao_nao_mudam`,
  `PropostasBaseTests.Criacoes_simultaneas_nunca_repetem_o_numero`,
  `PropostasBaseTests.Numeracao_so_o_admin_muda_e_vale_para_as_proximas`,
  `AceitePropostasTests.Vendedor_nao_cria_modelo_de_documento_nem_muda_a_numeracao` (novo).

#### PRO-04 Itens, desconto, frete, parcelas e total
- **Objetivo:** o total bate com a conta e com o servidor.
- **Pré-condições:** proposta aberta (PRO-01).
- **Passos:**
  1. Aba **Itens e pagamento**: **Adicionar item**; em **Produto ou descrição** digite "Consultoria"; **Qtd.** 2,
     **Preço** 1.000,00 (digite `100000`: a máscara entra pelos centavos), **Desc. %** 10.
  2. Em **Resumo / Condições**, preencha **Desconto geral** 50,00 e **Frete** 30,00 e clique em **Salvar condições**.
  3. Volte a **Itens e pagamento**, em **Parcelas** clique em **Adicionar parcela** e preencha **Vencimento**,
     **Valor** e **Descrição**.
  4. Digite desconto 150% num item e um desconto geral maior que o subtotal.
- **Resultado esperado:** Subtotal 1.800,00; Desconto 50,00; Frete 30,00; **Total 1.780,00**; "Condições salvas.". O
  servidor devolve o mesmo valor (sem a nota "O servidor calculou um valor diferente"). Desconto por item limitado a
  100%; o total nunca fica negativo. Preço de tipo errado é recusado (422).
- **Cobertura automatizada:** E2E `propostas.e2e.ts` > "itens, totais e condições batem com o servidor"; INT
  `PropostasTests.Recalcular_soma_itens_com_desconto_e_frete`, `PropostasTests.Valor_nunca_fica_negativo`,
  `PropostasTests.Item_com_valor_de_tipo_errado_da_422`; VIT `aceitePropostaTotais.spec.ts` (novo).

#### PRO-05 Moeda da proposta
- **Objetivo:** valores e documento usam a moeda da proposta.
- **Pré-condições:** moeda USD cadastrada em Configurações > Opções pré-cadastradas > **Moedas**.
- **Passos:**
  1. Em **Resumo / Condições** (ou na criação), escolha a moeda USD.
  2. Aba **Documento**, **Pré-visualização**, com um modelo que tenha `$proposta.Valor`.
- **Resultado esperado:** os valores da proposta e do documento aparecem com o símbolo da moeda (por exemplo
  `US$ 500,00`), nunca com `R$` fixo.
- **Cobertura automatizada:** INT `AceitePropostasTests.Documento_gerado_usa_o_simbolo_da_moeda_da_proposta` (novo); VIT
  `aceitePropostaTotais.spec.ts` > "moeda da proposta" (novo), `CampoMoeda.spec.ts`. A escolha da moeda na tela é manual.

#### PRO-06 Item com kit e escolha das partes
- **Objetivo:** vender um kit escolhendo as partes e levá-las ao documento.
- **Pré-condições:** produto kit com grupo "apenas um" e parte opcional (Produtos).
- **Passos:**
  1. Em **Itens e pagamento**, adicione o kit como produto. No modal **Partes de {kit}** escolha uma parte em cada
     grupo e marque as opcionais; clique em **Confirmar**.
  2. Clique no lápis **Trocar as partes de {kit}** e mude uma escolha.
  3. Gere o documento (PRO-10) e **Revise** (PRO-08).
- **Resultado esperado:** o item lista as partes escolhidas (fixas, uma por grupo, opcionais marcadas); o documento as
  mostra; a revisão e a cópia levam as mesmas partes. Escolher duas partes de um grupo "apenas um" é recusado.
- **Cobertura automatizada:** INT `KitsProdutoTests.Proposta_guarda_as_partes_mostra_no_documento_e_copia_na_revisao`,
  `KitsProdutoTests.Negocio_exige_escolha_do_grupo_apenas_um_e_guarda_as_partes`; VIT `kitProduto.spec.ts` (5 testes).
  O modal de partes na tela é **manual** (sem e2e; o fluxo equivalente do negócio também é manual).

#### PRO-07 Duplicar proposta
- **Objetivo:** copiar uma proposta como ponto de partida.
- **Pré-condições:** proposta com itens, parcelas e campos preenchidos.
- **Passos:** na proposta, **Mais > Duplicar**.
- **Resultado esperado:** toast `Cópia criada: PRO-{novo}-1`; a cópia tem os mesmos itens, parcelas e campos, número
  novo, revisão 1, sem aprovação, sem link e sem resposta. A original não muda.
- **Cobertura automatizada:** E2E `propostas-codigo.e2e.ts` > "duplicar cria cópia com número novo"; INT
  `PropostasBaseTests.Duplicar_copia_itens_parcelas_e_campos_com_numero_novo_e_sem_aprovacao`.

#### PRO-08 Revisar e revisão antiga só leitura
- **Objetivo:** guardar o histórico sem perder o que foi enviado.
- **Pré-condições:** proposta com itens.
- **Passos:**
  1. Clique em **Revisar**. Confira o código (`PRO-{n}-2`).
  2. Abra a aba **Revisões** e clique em **Abrir** na revisão 1.
  3. Na revisão 1, tente alterar um item.
  4. Em **Propostas**, confira a lista.
- **Resultado esperado:** toast `Revisão criada: PRO-{n}-2`. A revisão 1 mostra "Esta é uma revisão antiga, guardada como
  histórico, e não pode ser alterada. A revisão que vale é a PRO-{n}-2." com **Abrir a revisão atual**; só sobra o botão
  **Duplicar**. Pela API, qualquer alteração responde 422 (`... é uma revisão antiga e não pode ser alterada.`). A lista
  mostra só a revisão atual. Excluir a revisão 2 devolve a vez para a 1. O número não muda mais depois da primeira
  revisão.
- **Cobertura automatizada:** E2E `propostas-revisoes.e2e.ts` > "revisar deixa a anterior só para consulta e a lista
  mostra só a atual"; INT `PropostasRevisoesTests.Revisar_copia_o_conteudo_no_mesmo_numero_e_a_anterior_fica_so_para_consulta`,
  `...Numero_nao_muda_depois_que_a_proposta_tem_revisoes`, `...Excluir_a_revisao_atual_devolve_a_vez_para_a_anterior`,
  `...Revisoes_simultaneas_geram_uma_so`.

#### PRO-09 Comparar revisões
- **Objetivo:** ver o que mudou entre duas revisões.
- **Pré-condições:** duas revisões com diferença em item, condição e parcela.
- **Passos:** aba **Revisões**; confira a comparação inicial; em **Comparar revisões** escolha **Revisão de origem** e
  **Revisão de destino** e clique em **Comparar**.
- **Resultado esperado:** "Condições alteradas" (antes e depois), "Itens alterados" com os selos Incluído, Removido e
  Alterado, "Parcelas alteradas". Revisões iguais mostram "As duas revisões têm o mesmo conteúdo.".
- **Cobertura automatizada:** E2E `propostas-revisoes.e2e.ts` > "compara duas revisões"; VIT `compararRevisoes.spec.ts`
  (6 testes).

#### PRO-10 Documento gerado do modelo: prévia, gerar e salvar
- **Objetivo:** o cliente vê exatamente o documento salvo.
- **Pré-condições:** modelo de proposta com seções e campos (por exemplo `$cliente.Nome`, `$proposta.Valor`, tabela de
  itens); proposta com itens.
- **Passos:**
  1. Aba **Documento**; escolha o modelo; clique em **Pré-visualização**.
  2. Confira os avisos (inclua no modelo um campo que não existe, como `$proposta.CampoQueNaoExiste`).
  3. Clique em **Gerar e salvar**; depois mude um item da proposta e volte à aba.
  4. Clique em **Documento salvo**.
- **Resultado esperado:** a prévia preenche cliente, valores (moeda, extenso, data), repete a linha de cada item e
  oculta o que a condição esconde; o campo inexistente gera aviso e **não aparece** no documento; nada é gravado na
  prévia. Depois de **Gerar e salvar** o toast é "Documento gerado e salvo na proposta."; mudar a proposta mostra o
  aviso de documento desatualizado. Scripts e eventos digitados no modelo não chegam ao resultado. Em revisão antiga só
  aparece o documento salvo.
- **Cobertura automatizada:** E2E `propostas-documento.e2e.ts` > "aba Documento mostra prévia com avisos, gera e o link
  público mostra o documento"; INT `PropostasDocumentoTests.*` (5), `MotorDocumentoTests.*` (12, inclusive o HTML real da
  Ploomes).

#### PRO-11 Editor de modelo: campos, blocos, cabeçalho, rodapé e margens
- **Objetivo:** montar e salvar um modelo.
- **Pré-condições:** administrador.
- **Passos:**
  1. Configurações > Propostas e vendas > **Modelos de documento** > **Novo modelo**; informe o nome e clique em
     **Criar e editar**.
  2. Na barra lateral **Campos**, escolha o **Formato ao inserir** "Moeda (R$ 1.234,56)" e clique num campo de valor;
     use a busca **Buscar campo...**.
  3. Na aba **Blocos**, insira **Tabela de itens** e **Quebra de página**.
  4. Abas **Cabeçalho** e **Rodapé**: escreva um texto. Abra a gaveta de configurações, grupo **Página**: mude as
     margens e marque **Numerar páginas**; clique em **Concluir**.
  5. Clique em **Salvar**; saia e volte.
  6. Na lista, use **Duplicar {nome}** e **Excluir {nome}**.
- **Resultado esperado:** "Modelo salvo."; campos e blocos persistem; margens e cabeçalho/rodapé valem na prévia e no
  PDF; sair com alterações pede confirmação ("Há alterações não salvas no modelo. Sair mesmo assim?"); a cópia nasce
  sem a marca de padrão; excluir pede confirmação e mantém documentos já gerados nas propostas.
- **Cobertura automatizada:** E2E `propostas-documento.e2e.ts` > "editor insere campos e blocos e salva cabeçalho e
  margens" e "lista de modelos duplica e exclui pela tela"; INT `PropostasModelosTests.Duplicar_copia_secoes_e_alcance_mas_nao_o_padrao`.

#### PRO-12 PDF da proposta e PDF de teste
- **Objetivo:** baixar um PDF fiel ao documento.
- **Pré-condições:** Chromium no servidor; proposta com documento salvo.
- **Passos:**
  1. Aba **Documento**, clique em **Baixar PDF**.
  2. No editor do modelo, **Pré-visualizar**, escolha a proposta em **Proposta da pré-visualização** e clique em
     **Baixar PDF de teste**.
  3. Abra o PDF.
- **Resultado esperado:** arquivo `PRO-{n}-1 - {título}.pdf` em A4, uma página por seção quando marcado, cabeçalho e
  rodapé repetidos em todas as páginas, "Página N de M" se ativado. O PDF de teste usa o modelo escolhido e **não grava**
  nada na proposta. Sem modelo nem documento a tela explica o motivo ("Nenhum modelo de documento cadastrado...").
  Sem Chromium: erro 503 com o motivo.
- **Cobertura automatizada:** INT `PropostasPdfTests.Equipe_baixa_o_pdf_com_uma_pagina_por_secao_e_nome_do_codigo`,
  `...Pdf_de_teste_usa_o_modelo_escolhido_sem_gravar`, `...Proposta_sem_modelo_nem_documento_explica_o_motivo`,
  `...Pdf_so_busca_imagens_em_endereco_publico` (exigem Chromium na máquina); E2E `propostas-documento.e2e.ts` baixa o
  PDF pela equipe e pelo cliente.

#### PRO-13 Enviar por e-mail
- **Objetivo:** mandar a proposta por e-mail com botão para o link e PDF.
- **Pré-condições:** SMTP configurado (em teste, Mailpit); contato com e-mail.
- **Passos:**
  1. Clique em **Enviar**. Aba **E-mail**: confira o **Para \*** já preenchido com o destinatário.
  2. Digite `nao-e-email` em **Para \*** e tente enviar.
  3. Corrija; preencha **Cópia**, **Assunto \***, **Mensagem**; marque **Anexar o PDF da proposta**; clique em **Ver
     como o cliente recebe** e depois em **Enviar e-mail**.
  4. Abra a aba **Envios**.
- **Resultado esperado:** passo 2: `E-mail inválido: nao-e-email` e o envio não sai. Passo 3: toast "E-mail enviado para
  ...". O e-mail leva a mensagem como texto (HTML digitado aparece escapado), o botão **Ver a proposta**, o código e a
  validade; o PDF vai anexo; **Responder** vai para o responsável. Em **Envios** aparece a linha (Quando, Como "E-mail",
  Para, Por, Situação "Enviado"). Se o servidor de e-mail recusar, a linha fica "Falhou" com o motivo e há **Reenviar**
  (mesmos destinatários, assunto, mensagem e anexo). Mais de 10 destinatários, assunto vazio e quebra de linha no
  assunto são tratados no servidor. Proposta com aprovação pendente ou rejeitada não pode ser enviada (PRO-22).
- **Cobertura automatizada:** E2E `propostas-envio.e2e.ts` > "envia por e-mail e o envio aparece no histórico"; INT
  `PropostasEnvioTests.Envia_por_email_com_link_proprio_pdf_e_resposta_para_o_responsavel`,
  `...Email_invalido_ou_sem_destinatario_e_recusado_e_falha_do_servidor_fica_registrada`,
  `...Reenviar_tenta_de_novo_so_o_email_que_falhou_com_os_mesmos_dados`,
  `...Revisao_antiga_nao_e_enviada`. O recebimento real em caixa de cliente (SES) é **manual**.

#### PRO-14 WhatsApp, link e rastreio de abertura
- **Objetivo:** enviar por outros canais e saber quando o cliente abriu.
- **Pré-condições:** destinatário com celular; automação opcional com gatilho **Proposta visualizada**.
- **Passos:**
  1. **Enviar** > aba **WhatsApp**: confira **Celular \*** e a mensagem; clique em **Abrir WhatsApp**.
  2. **Enviar** > aba **Link**: clique em **Gerar e copiar link**.
  3. Abra o link numa janela anônima duas vezes seguidas.
  4. Aba **Envios** e o cabeçalho da proposta.
- **Resultado esperado:** o WhatsApp abre (`wa.me`) com o celular, o texto e o link prontos; o envio aparece como "Aberto no
  WhatsApp" e o de link como "Link copiado" (o sistema não sabe se o vendedor terminou o envio). As aberturas contam por
  envio, sem repetir a mesma visita em 30 minutos; o cabeçalho mostra "Enviada há ... · aberta N vezes". A primeira
  abertura dispara "Proposta visualizada".
- **Cobertura automatizada:** E2E `propostas-envio.e2e.ts` > "WhatsApp abre o wa.me com o celular do contato e o link
  copiado conta a abertura"; INT `PropostasEnvioTests.Whatsapp_monta_o_link_com_o_celular_e_a_mensagem`,
  `...Aberturas_contam_por_envio_sem_repetir_a_mesma_visita`, `AparenciaEmailsTests.Whatsapp_usa_o_ddi_do_pais_da_conta`.

#### PRO-15 Cliente aceita pelo link com assinatura desenhada
- **Objetivo:** o aceite fica provado e a equipe é informada.
- **Pré-condições:** proposta compartilhada (PRO-14), sem aprovação pendente.
- **Passos:**
  1. Janela anônima: abra o link. Confira valor, validade e o documento.
  2. Clique em **Aceitar proposta**. Tente **Confirmar aceite** sem nome e sem assinatura.
  3. Preencha **Seu nome \***, **Seu e-mail (opcional)**, desenhe em **Área de assinatura** (use **Limpar** uma vez) e
     clique em **Confirmar aceite**.
  4. Recarregue o link. Depois, como vendedor, abra a proposta.
- **Resultado esperado:** passo 2: "Informe seu nome para aceitar." e "Desenhe sua assinatura para aceitar."; passo 3:
  "Proposta aceita. Obrigado!"; no link aparece "Aceita por {nome} em {data}" com a assinatura e os botões somem. Na
  proposta, a seção **Resposta do cliente** mostra quem, e-mail, origem, os 12 primeiros dígitos do hash do documento e a
  assinatura; a resposta fica "Aceita pelo cliente" e a aprovação "Aprovada". Tentar responder de novo mantém a primeira
  resposta (409). O servidor recusa assinatura que não seja PNG de até 300 KB. O gatilho "Proposta aprovada" é publicado.
- **Cobertura automatizada:** E2E `propostas.e2e.ts` > "cliente aceita pelo link público, sem login"; INT
  `PropostasAceiteTests.Aceite_guarda_assinatura_navegador_e_hash_do_documento_visto`,
  `PropostasTests.Cliente_aceita_pelo_link_e_nao_responde_duas_vezes`, `PropostasTests.Aceite_sem_nome_ou_email_valido_da_400`,
  `PropostasTests.Chave_publica_nao_pode_ser_escolhida_pelo_cliente`.

#### PRO-16 Comprovante do aceite no PDF
- **Objetivo:** o PDF da proposta aceita traz a prova.
- **Pré-condições:** proposta aceita (PRO-15); Chromium no servidor.
- **Passos:** na proposta, aba **Documento** > **Baixar PDF**; no link do cliente, **Baixar PDF**.
- **Resultado esperado:** última página **Comprovante de aceite** com quem aceitou, e-mail, data e hora de Brasília, IP,
  navegador, hash do documento e a assinatura, nos dois PDFs.
- **Cobertura automatizada:** INT `PropostasAceiteTests.Pdf_da_proposta_aceita_tem_o_comprovante_no_fim`.

#### PRO-17 Cliente recusa com motivo
- **Objetivo:** registrar a recusa e o motivo.
- **Pré-condições:** proposta compartilhada, ainda sem resposta.
- **Passos:** no link, **Recusar**; preencha **Motivo (opcional)**; **Confirmar recusa**. Depois veja a proposta na equipe.
- **Resultado esperado:** "Resposta registrada. Você recusou a proposta."; na proposta a resposta é "Recusada pelo
  cliente" com o **Motivo** (ou "Não informado"). Uma resposta posterior (aceite ou recusa) é recusada com 409. O gatilho
  "Status mudou" é publicado.
- **Cobertura automatizada:** E2E `propostas.e2e.ts` > "cliente recusa pelo link com motivo"; INT
  `PropostasTests.Cliente_recusa_pelo_link_com_motivo`.

#### PRO-18 Link vencido, revisão antiga, link inexistente e avisos de vencimento
- **Objetivo:** o cliente não responde o que não vale mais, e a equipe é avisada antes de vencer.
- **Pré-condições:** uma proposta com validade já passada; uma proposta com revisão posterior e link da revisão antiga.
- **Passos:**
  1. Abra o link da proposta vencida.
  2. Abra o link da revisão antiga.
  3. Abra `/p/chave-que-nao-existe`.
  4. Numa proposta sem resposta, ajuste a **Validade da proposta** para daqui a 2 dias e confira o cabeçalho.
- **Resultado esperado:** 1: "O prazo desta proposta terminou em dd/mm/aaaa..." e nenhum botão de resposta. 2: "Esta
  proposta foi substituída por uma revisão mais nova (PRO-{n}-2) e não aceita mais resposta." 3: "Proposta não
  encontrada". 4: "Vence em 2 dias" (e "Vence hoje", "Vence amanhã", "Venceu em dd/mm" nos outros casos). O serviço de
  vencimento (a cada 10 minutos) publica uma vez "Proposta vencendo" (3 dias antes) e "Proposta expirada"; mudar a
  validade rearma o aviso.
- **Cobertura automatizada:** E2E `propostas-revisoes.e2e.ts` > "link da revisão antiga avisa e não aceita resposta",
  `propostas.e2e.ts` > "link inexistente mostra aviso"; INT `PropostasEnvioTests.Link_vencido_abre_com_aviso_e_nao_aceita_resposta`,
  `PropostasTests.Proposta_vencida_abre_com_aviso_e_nao_responde`, `PropostasRevisoesTests.Link_da_revisao_antiga_avisa_qual_vale_e_nao_aceita_resposta`,
  `PropostasAceiteTests.Vencendo_e_expirada_saem_uma_vez_e_voltam_se_a_validade_mudar`; VIT `vencimentoProposta.spec.ts`.

#### PRO-19 Modelos por equipe, funil e tipo; formulário por modelo
- **Objetivo:** cada vendedor vê só os modelos dele, e o certo já vem escolhido.
- **Pré-condições:** administrador; duas equipes; dois funis; dois modelos de proposta e um de documento; um vendedor da
  equipe A com negócio no funil 1.
- **Passos:**
  1. No editor do modelo 1, abra a gaveta de configurações, grupo **Uso**: marque só a **Equipe A** em **Equipes que
     usam**, marque o **Funil 1** em **Padrão nos funis** e salve.
  2. No modelo 2, marque **Modelo padrão da empresa**. Confira que a marca saiu de outro modelo padrão.
  3. No modelo de documento, escolha um **Formulário do modelo** com um campo obrigatório.
  4. Como vendedor da equipe A, abra **Novo** com um negócio do funil 1; depois como vendedor de outra equipe.
  5. Na aba **Resumo / Condições** de uma proposta que usa o modelo com formulário, deixe o campo obrigatório vazio e
     clique em **Salvar condições**.
- **Resultado esperado:** 1 e 2: só um padrão da empresa e um por funil (e por tipo); 4: o vendedor da equipe A vê o
  modelo 1 já escolhido no funil 1; o de outra equipe não vê o modelo 1. O modelo de documento só aparece ao criar
  Documento. 5: `Preencha o campo "X".`; o servidor também aplica os obrigatórios. Pela API, escolher modelo fora do
  alcance ou de outro tipo responde 422.
- **Cobertura automatizada:** E2E `propostas-documento.e2e.ts` > "painel Uso define o padrão e a nova proposta já vem com
  ele"; INT `PropostasModelosTests.Equipe_e_funil_decidem_quais_modelos_aparecem_e_qual_vem_escolhido`,
  `...Padrao_da_empresa_e_padrao_do_funil_sao_unicos_e_validados`, `PropostasModelosTipoTests.*` (5, inclusive
  `Formulario_do_modelo_aplica_os_obrigatorios_no_servidor`). A escolha de equipes na tela é **manual**.

#### PRO-20 "Permitir gerar propostas" no funil e proposta em tela cheia
- **Objetivo:** controlar por funil se há propostas e como elas abrem.
- **Pré-condições:** administrador; dois funis com um negócio cada.
- **Passos:**
  1. Configurações > Geral > **Funis** > funil 1: desmarque **Permitir gerar propostas** e salve.
  2. Abra um negócio do funil 1.
  3. No funil 2, marque **Abrir propostas em tela cheia** e salve. Abra uma proposta ligada a um negócio dele.
  4. Clique em **Sair**.
- **Resultado esperado:** 2: não há **Nova proposta** no negócio nem na aba **Propostas**; criar proposta ligada a ele
  pela API responde 422 `O funil "X" não permite gerar propostas.` (as propostas que já existem continuam editáveis). 3:
  a proposta ocupa a tela, sem menu lateral, com o botão **Sair**. 4: volta ao negócio.
- **Cobertura automatizada:** INT `FunilOpcoesTests.Proposta_ligada_a_negocio_de_funil_que_nao_permite_e_recusada`;
  E2E `aceite-propostas.e2e.ts` > "funil sem "Permitir gerar propostas" esconde Nova proposta, e o funil em tela cheia
  mostra Sair" (novo, a rodar pelo integrador).

#### PRO-21 Gerar pedido só de proposta aprovada ou aceita (nunca de documento)
- **Objetivo:** pedido só nasce de proposta liberada, uma vez.
- **Pré-condições:** módulo de pedidos disponível; proposta e documento.
- **Passos:**
  1. Numa proposta aguardando resposta e sem aprovação, procure **Gerar pedido** (menu **Mais**: nota "Gerar pedido
     aparece depois de aprovada ou aceita pelo cliente.").
  2. Faça o cliente aceitar (PRO-15). Clique em **Gerar pedido**.
  3. Tente gerar de novo.
  4. Num **Documento** aprovado, procure **Gerar pedido**.
- **Resultado esperado:** 1: o botão não aparece; pela API, 422 `Só uma proposta aprovada ou aceita pelo cliente pode gerar
  pedido.` 2: toast "Pedido gerado.". 3: 422 `Esta proposta já gerou um pedido.` 4: o botão não aparece e a API responde
  422 `Um documento não gera pedido.` (correção feita neste aceite, seção 6). Revisão antiga e modelo também não geram.
- **Cobertura automatizada:** INT `AceitePropostasTests.Pedido_so_sai_de_proposta_aprovada_ou_aceita_uma_vez_e_nunca_de_documento`
  (novo); `PropostasRevisoesTests` cobre a revisão antiga.

### Aprovações

#### PRO-22 Regra de proposta com dois níveis: só envia depois de aprovada
- **Objetivo:** proposta com desconto alto passa pelos aprovadores antes de sair.
- **Pré-condições:** administrador; dois aprovadores (usuários A e B); um cliente de teste.
- **Passos:**
  1. Configurações > Propostas e vendas > **Fluxos de aprovação** > **Novo fluxo**. **Nome** "Desconto alto";
     **Vale para** Proposta; **Tipo** Controle de alçada; **Adicionar grupo**, condição **Cliente** igual ao cliente de
     teste **E outra condição** **Desconto total (%)** maior que 10; **Adicionar nível** com o usuário A e outro nível
     com o usuário B; **Salvar fluxo** ("Fluxo salvo.").
  2. Como vendedor, crie uma proposta do cliente de teste com um item com desconto de 20%.
  3. Abra o bloco **Aprovação**; tente **Enviar** e **Compartilhar** (menu **Mais**).
  4. Como usuário A, em **Aprovações > Pendentes para mim** clique em **Aprovar**; depois como usuário B.
  5. Volte à proposta e envie.
- **Resultado esperado:** 2: a proposta nasce com aprovação **Pendente** e aparece o aviso "Esta proposta se enquadra em
  um fluxo de aprovação e foi enviada para aprovação."; 3: **Enviar** e **Compartilhar** ficam desabilitados com o texto
  "Esta proposta está aguardando aprovação e só pode ser compartilhada depois de aprovada." (a API responde 422 também no
  e-mail e na assinatura eletrônica); 4: usuário B só vê a solicitação depois do A aprovar ("Nível aprovado. Segue para o
  nível 2."); um usuário que não é aprovador recebe 403; 5: aprovada, o envio funciona.
- **Cobertura automatizada:** INT `FluxosAprovacaoTests.Proposta_com_desconto_passa_pelos_niveis_e_so_e_enviada_depois_de_aprovada`,
  `AceiteAprovacoesTests.Proposta_aprovada_volta_para_aprovacao_ao_mudar_o_valor_e_enquanto_nao_aprovar_nao_sai_por_email`
  (novo); E2E `propostas.e2e.ts` > "rejeitada na aprovação não pode ser compartilhada". A criação da regra com dois
  níveis na tela é **manual** (o e2e cobre a regra de negócio, PRO-26).

#### PRO-23 Rejeitar exige motivo; mudar a proposta reabre a aprovação
- **Objetivo:** rejeição explicada e proposta que mudou volta para aprovar.
- **Pré-condições:** regra de proposta ativa (PRO-22) e uma proposta pendente.
- **Passos:**
  1. Como aprovador, em **Aprovações > Pendentes para mim**, clique em **Rejeitar** no cartão e, no modal, clique em
     **Rejeitar** sem escrever.
  2. Escreva o motivo ("Desconto acima da política") e confirme.
  3. Abra a aba **Histórico**.
  4. Como vendedor, altere o **Frete** da proposta rejeitada e salve.
  5. Aprove a proposta e altere o frete de novo.
- **Resultado esperado:** 1: "Informe o motivo da rejeição."; 2: toast "Proposta rejeitada." e o cartão sai das
  pendentes; 3: o cartão aparece como **Rejeitada** com o comentário; 4: a proposta volta a **Pendente** com nova
  solicitação; 5: depois de aprovada, mudar valor, desconto, frete, moeda, cliente, responsável, parcelas, itens ou kits
  também reabre a aprovação. Sem regra aplicável, **Aprovar** e **Rejeitar** manuais ficam no menu **Mais** (rejeitar sem
  regra não exige motivo).
- **Cobertura automatizada:** INT `FluxosAprovacaoTests.Proposta_rejeitada_exige_motivo_e_volta_a_aprovacao_quando_muda`,
  `AceiteAprovacoesTests.Proposta_aprovada_volta_para_aprovacao_ao_mudar_o_valor_e_enquanto_nao_aprovar_nao_sai_por_email`
  (novo); E2E `aceite-propostas.e2e.ts` > "aprovador rejeita a proposta com motivo e ela vai para o Histórico" (novo, a
  rodar pelo integrador) e `propostas.e2e.ts` > "rejeitada na aprovação não pode ser compartilhada".

#### PRO-24 Negócio só é ganho depois de aprovado; reabre ao mudar valor ou responsável
- **Objetivo:** negócios grandes passam pela diretoria antes de ganhar.
- **Pré-condições:** regra de negócio (Vale para Negócio, condição Valor maior que 50.000 e um funil de teste, nível
  com um aprovador); negócio de R$ 250.000 nesse funil e um de R$ 10.000.
- **Passos:**
  1. No negócio grande, clique em **Ganhar**.
  2. No modal **Ganhar negócio**, leia o alerta e clique em **Solicitar aprovação**.
  3. Como aprovador, em **Aprovações** clique em **Aprovar** no cartão `Aprovação do negócio Negócio {id}`.
  4. Volte ao negócio e **Marcar como ganho**.
  5. Antes de ganhar, mude o **Valor** (ou o responsável) de um negócio já aprovado.
  6. No negócio pequeno, clique em **Ganhar**.
- **Resultado esperado:** 1: alerta "Este negócio precisa de aprovação para ser ganho (regra ...)" mais a mensagem da regra,
  e **Marcar como ganho** desabilitado; 2: toast "Aprovação solicitada. Os aprovadores veem o pedido em Aprovações." e o
  alerta passa a "aguardando aprovação (nível 1 de 1)" (pedir de novo é recusado: 422); 3 e 4: aprovado, ganha; rejeitado,
  o alerta diz "foi rejeitado na aprovação" e ganhar é recusado; 5: a aprovação é cancelada ("Reiniciada: o negócio foi
  alterado durante a aprovação.") e o negócio volta a exigir novo pedido (mudar só o título não reabre); 6: sem
  pendência de aprovação. O administrador também precisa da aprovação para ganhar.
- **Cobertura automatizada:** INT `FluxosAprovacaoTests.Negocio_que_se_enquadra_so_e_ganho_depois_de_aprovado`,
  `...Mudar_o_valor_do_negocio_aprovado_reabre_a_aprovacao_e_rejeicao_bloqueia`,
  `AceiteAprovacoesTests.Trocar_o_responsavel_do_negocio_aprovado_reabre_a_aprovacao` (novo); E2E `aprovacao-negocio.e2e.ts` >
  "negócio pede aprovação no ganhar e, aprovado, pode ser ganho".

#### PRO-25 Quem aprova, E/OU nas condições, ordem das regras e regra de alerta
- **Objetivo:** o motor escolhe a regra e o aprovador certos.
- **Pré-condições:** administrador; usuários com perfil Gerente e Vendedor.
- **Passos:**
  1. Crie uma regra de negócio com **Qualquer usuário do perfil** "Gerente" como aprovador. Peça aprovação de um negócio
     que se enquadra. Entre como gerente e como vendedor.
  2. Peça aprovação de outro negócio e decida como **administrador** (que não está no nível).
  3. Crie uma regra com **Grupo 1** (cliente 1 **E** valor maior que 1.000) e **OU grupo 2** (cliente 2). Teste negócios
     do cliente 1 com R$ 500 e R$ 5.000, e do cliente 2 com R$ 10.
  4. Crie duas regras para o mesmo cliente, com **Ordem de verificação** 2 e 9 e mensagens diferentes.
  5. Crie uma regra do tipo **Alerta (não gera solicitação)** para outro cliente e peça aprovação de um negócio dele.
- **Resultado esperado:** 1: o gerente vê a solicitação e decide; o vendedor não a vê e recebe 403 ("Você não é aprovador
  do nível 1 desta solicitação."); decidir de novo é recusado ("Esta solicitação já foi concluída."). 2: o administrador
  decide e o passo mostra a marca de fora da alçada. 3: cliente 1 com R$ 500 não se enquadra (E); cliente 2 se enquadra
  (OU). 4: vale a mensagem da regra de menor ordem. 5: nenhuma pendência de aprovação e o pedido é recusado com "Nenhuma
  regra de aprovação ativa se aplica a este negócio.".
- **Cobertura automatizada:** INT `AceiteAprovacoesTests.Aprovador_por_perfil_decide_e_administrador_decide_fora_da_alcada`,
  `...Grupos_sao_OU_filtros_do_grupo_sao_E_e_a_primeira_regra_por_ordem_vale`,
  `...Regra_de_alerta_nunca_gera_solicitacao_e_nao_exige_nivel` (todos novos). A montagem das condições na tela é
  **manual** (o e2e `aprovacao-negocio.e2e.ts` > "admin cria a regra de negócio na tela" cobre uma condição de funil).

#### PRO-26 Cadastrar, duplicar, desativar e excluir regras
- **Objetivo:** administrar as regras sem perder o histórico.
- **Pré-condições:** administrador; vendedor para a recusa.
- **Passos:**
  1. Configurações > Propostas e vendas > **Fluxos de aprovação** > **Novo fluxo**. Clique em **Salvar fluxo** sem nome e
     sem nível; depois preencha: Vale para **Negócio**, uma condição **Funil**, um **Usuário aprovador 1 do nível 1**.
  2. Na lista, use **Duplicar**; edite e ative a cópia.
  3. **Desativar** a regra com um pedido em andamento.
  4. Tente **Excluir** uma regra que já teve solicitações; depois uma que nunca teve.
  5. Como vendedor, tente abrir Configurações.
- **Resultado esperado:** 1: "Informe o nome do fluxo." e "Inclua ao menos um nível de aprovação." antes de salvar; salvo:
  "Fluxo salvo." e a linha mostra "Negócio". 2: "Cópia criada, inativa. Ajuste e ative quando estiver pronta." (com níveis,
  aprovadores, mensagem e opções). 3: "Fluxo desativado. Solicitações em andamento dele foram canceladas." e o negócio deixa
  de depender de aprovação. 4: com histórico, a exclusão é recusada ("Este fluxo já tem solicitações no histórico e não
  pode ser excluído. Desative-o para que deixe de ser aplicado."); sem histórico, "Fluxo excluído.". 5: o vendedor não
  administra regras (403 na API). O servidor também valida: nome vazio, tipo inválido, aprovador que não é usuário ativo
  da empresa, mais de 10 níveis, mensagem acima de 500 caracteres, condição sem valor.
- **Cobertura automatizada:** INT `EmailAutomacaoEAprovacaoTests.Duplicar_regra_cria_copia_inativa_com_niveis_e_opcoes`,
  `FluxosAprovacaoTests.Fluxo_de_negocio_aceita_so_campos_do_negocio_e_lista_traz_a_entidade`,
  `AceiteAprovacoesTests.Desativar_a_regra_cancela_o_pedido_em_andamento_e_excluir_com_historico_e_recusado`,
  `...Cadastro_da_regra_recusa_dados_incompletos_com_mensagem_clara`, `...Vendedor_nao_cadastra_regra_de_aprovacao` (os três
  últimos novos); E2E `aprovacao-negocio.e2e.ts` > "admin cria a regra de negócio na tela".

#### PRO-27 E-mails da aprovação e mensagem com variáveis
- **Objetivo:** os aprovadores são avisados, e quem pediu sabe o resultado.
- **Pré-condições:** SMTP (Mailpit em teste); regra com **Notificar aprovadores por e-mail**, **Avisar quem pediu quando
  for aprovado ou rejeitado**, dois níveis e **Mensagem ao solicitante** `Fale com a diretoria sobre "$negocio.Titulo"
  ($negocio.Valor).`.
- **Passos:**
  1. Peça a aprovação de um negócio (administrador pede).
  2. Aprove o nível 1; depois o nível 2 (ou rejeite com comentário).
  3. Peça aprovação e decida como o próprio solicitante (administrador).
- **Resultado esperado:** 1: o aprovador do nível 1 (marcado em **Avisar**) recebe "Aprovação pendente: {título}" com
  cliente, valor, observação e o link **Abrir as aprovações**; quem pediu não recebe; o nível 2 ainda não recebe. 2:
  só ao passar de nível o nível 2 é avisado; ao final, quem pediu recebe "Aprovação aprovada: ..." ou "Aprovação
  rejeitada: ..." com o comentário (não a cada nível). 3: quem decide o próprio pedido não recebe e-mail dele. No negócio,
  a pendência mostra a mensagem com as variáveis trocadas. HTML digitado em título e observação sai escapado. Falha do
  SMTP não impede pedir nem decidir.
- **Cobertura automatizada:** INT `EmailAutomacaoEAprovacaoTests.Aprovadores_marcados_recebem_o_email_ao_pedir_e_ao_passar_de_nivel`,
  `...Sem_a_opcao_ligada_ninguem_e_avisado_e_falha_de_email_nao_impede_o_pedido`,
  `...Mensagem_da_regra_aceita_variaveis_do_registro`,
  `AceiteAprovacoesTests.Quem_pediu_e_avisado_da_aprovacao_so_no_fim_e_nunca_de_decisao_propria` (novo). A chegada na
  caixa real é **manual**.

#### PRO-28 Tela Aprovações: abas, histórico e atualização automática
- **Objetivo:** cada pessoa encontra o que precisa decidir e o que pediu.
- **Pré-condições:** uma solicitação pendente para o usuário A, pedida pelo usuário B.
- **Passos:**
  1. Como A, abra **Aprovações**. Veja **Pendentes para mim** (com contador), abra **Ver níveis** e **Abrir negócio**.
  2. Como B, abra **Solicitadas por mim**.
  3. Como A, decida. Abra **Histórico**.
  4. Com a tela de A aberta, peça uma nova aprovação como B e espere até 60 segundos; clique em **Atualizar**.
- **Resultado esperado:** A vê o cartão com valor, fluxo, quem pediu e os botões **Rejeitar** e **Aprovar** habilitados;
  B vê o mesmo pedido como "Em andamento", sem poder decidir; depois da decisão o cartão sai das pendentes de A e aparece no
  **Histórico** com a decisão e o comentário. As listas vazias dizem "Nenhuma aprovação aguardando você.", "Você ainda não
  solicitou aprovações." e "Ainda não há aprovações concluídas.". A tela atualiza sozinha a cada 60 segundos com a aba
  visível (e ao voltar para ela), e não atualiza com o modal aberto.
- **Cobertura automatizada:** INT `AceiteAprovacoesTests.Abas_solicitadas_e_historico_mostram_o_pedido_e_a_decisao` (novo),
  `FluxosAprovacaoTests.*`; E2E `aceite-propostas.e2e.ts` (aba Histórico, novo); VIT `aceitePropostaTotais.spec.ts` >
  "tela Aprovações (helpers)" (novo). **Manual:** a atualização automática de 60 s e o contador.

### Assinatura eletrônica

> Os cenários PRO-30 a PRO-33 dependem de **conta real** no provedor (ambiente de teste, sem validade jurídica). O
> sistema tem testes de integração com provedor **falso** e de HTTP simulado, que garantem a regra do AST, mas **não
> provam** que o formato real do provedor bate. Esta é a validação que só o cliente pode fazer.

#### PRO-29 Configurar a assinatura eletrônica (tela)
- **Objetivo:** o administrador liga e configura o provedor com segurança.
- **Pré-condições:** administrador; vendedor para a recusa.
- **Passos:**
  1. Configurações > Integrações > **Integrações e aplicativos**; role até **Assinatura eletrônica**.
  2. Escolha **Provedor** Clicksign e depois D4Sign; observe os campos e o **Endereço do webhook**.
  3. Volte a Clicksign, **Ambiente** "Teste (sandbox)", deixe desligado e clique em **Salvar**.
  4. Marque **Assinatura eletrônica ligada nesta empresa** sem informar token e clique em **Salvar**.
  5. Informe o token e o segredo, ligue e salve; depois salve de novo com os campos em branco.
  6. Como vendedor, abra a tela de integrações.
- **Resultado esperado:** 2: Clicksign mostra **Token de acesso** e **Segredo do webhook**; D4Sign mostra **tokenAPI**,
  **cryptKey** e **Cofre (UUID)** e o aviso "Ao salvar com outro provedor, as credenciais do anterior são descartadas.";
  o endereço termina em `/api/publico/assinatura/clicksign` ou `/d4sign`; **Testar conexão** fica desabilitado sem token.
  3: toast "Assinatura eletrônica salva.". 4: recusado ("Informe o token de acesso para ligar a assinatura eletrônica.");
  na D4Sign, "Informe a cryptKey da D4Sign..."; na Clicksign, "Informe o segredo do webhook (HMAC)...". 5: as credenciais
  aparecem como "configurado (deixe em branco para manter)" e **nunca** voltam para a tela, nem na resposta da API, nem
  no histórico; no banco ficam cifradas. 6: o vendedor recebe 403. **Remover credenciais** desliga e apaga.
- **Cobertura automatizada:** INT `AssinaturaEletronicaTests.Configuracao_guarda_cifrado_nunca_devolve_segredo_e_so_o_administrador_acessa`,
  `...Configuracao_valida_provedor_e_exige_token_para_ligar_e_testa_a_conexao`,
  `...Provedor_trocado_depois_do_envio_nao_confunde_credenciais`; E2E `aceite-propostas.e2e.ts` > "administrador vê os
  campos de cada provedor de assinatura eletrônica e salva a configuração" (novo). **Manual:** **Testar conexão** com
  token real (passo a passo em PRO-30).

#### PRO-30 Enviar uma proposta para assinatura (Clicksign, conta de teste)
- **Objetivo:** validar o envio real, o webhook e o PDF assinado.
- **Pré-condições:** conta de teste na Clicksign (sandbox); `App:UrlPublica` HTTPS e alcançável pela Clicksign (em teste
  local, um túnel apontando para a API); Chromium no servidor; proposta aguardando resposta, sem aprovação pendente, com
  contato com e-mail que você controla; Mailpit/SES para os e-mails.
- **Passos:**
  1. **Obter o token.** No painel da Clicksign, em Configurações, aba **API**, copie o **access token** do ambiente de
     teste (sandbox). Documentação: <https://developers.clicksign.com/docs/informacoes-gerais>.
  2. **Configurar.** Em **Assinatura eletrônica**: **Provedor** Clicksign, **Ambiente** "Teste (sandbox)", **Token de
     acesso**, e um **Segredo do webhook** (passo 3). Clique em **Salvar** e em **Testar conexão**: deve aparecer
     "Conexão confirmada.".
  3. **Cadastrar o webhook.** No painel da Clicksign, Configurações > aba **API** > **Adicionar Webhook**, cole o
     **Endereço do webhook** mostrado na tela (`{App:UrlPublica}/api/publico/assinatura/clicksign`). A Clicksign gera um
     **HMAC SHA256 Secret**: copie-o para o campo **Segredo do webhook** do AST e salve. Documentação:
     <https://ajuda.clicksign.com/article/737-adicionar-webhooks> e
     <https://developers.clicksign.com/docs/seguranca-de-webhooks>.
  4. Ligue **Assinatura eletrônica ligada nesta empresa** e salve.
  5. Na proposta, **Mais > Enviar para assinatura**. Em **Quem assina**, marque o contato do cliente e o responsável;
     acrescente **Outros e-mails** se quiser; clique em **Enviar para assinatura**.
  6. Confira a aba **Assinatura**.
- **Resultado esperado:** toast "Proposta enviada para assinatura."; a aba **Assinatura** mostra o envio **Aguardando**,
  o provedor, quem enviou, "0 de N assinaram" e cada signatário como **Aguardando**; cada signatário recebe o e-mail da
  Clicksign com o PDF da proposta (com o documento atual, gerado de novo no envio). Com aprovação pendente ou
  rejeitada, proposta já respondida, revisão antiga ou envio já em andamento, o envio é recusado com a mensagem do
  servidor. Falha no provedor (token errado, sem internet) aparece como erro e **não** deixa vínculo.
- **Cobertura automatizada:** INT `AssinaturaEletronicaTests.Envio_cria_o_envelope_com_o_pdf_atual_e_os_signatarios_e_guarda_o_vinculo`,
  `...Envio_recusa_signatario_invalido_e_falha_do_provedor_nao_deixa_vinculo`,
  `...Proposta_ja_respondida_nao_vai_para_assinatura`, `...Sem_configuracao_o_envio_e_recusado_e_a_proposta_informa_que_nao_ha_assinatura`;
  `Assinatura/ProvedoresHttpTests` (Clicksign com HTTP simulado). **Manual:** tudo o que depende da conta real (formato
  da API v3, e-mail do provedor, PDF recebido).

#### PRO-31 Situação por signatário, atualizar, cancelar e consulta periódica
- **Objetivo:** acompanhar cada assinatura e cancelar.
- **Pré-condições:** envio do PRO-30 em andamento.
- **Passos:**
  1. Um signatário assina pelo e-mail da Clicksign. Na proposta, clique em **Atualizar situação**.
  2. Sem clicar em nada, espere até ~10 minutos (ou desligue o webhook no painel para testar a consulta de reserva).
  3. Clique em **Cancelar envio** e confirme em **Sim, cancelar**.
  4. Clique em **Enviar de novo para assinatura**.
- **Resultado esperado:** 1: toast "Situação atualizada."; o signatário passa a **Assinado** (com data) e o envio mostra
  "1 de N assinaram", ainda **Aguardando**. 2: o resultado do webhook ou da consulta periódica aparece sem ação do
  usuário. 3: toast "Envio cancelado."; o envio e os signatários pendentes ficam **Cancelado** no AST e no provedor, e a
  proposta continua aguardando resposta (não é recusada). 4: um novo envio é permitido; o anterior aparece em "Envios
  anteriores". Se o provedor estiver fora do ar, a consulta periódica registra o aviso e não altera nada.
- **Cobertura automatizada:** INT `AssinaturaEletronicaTests.Atualizar_consulta_o_provedor_na_hora`,
  `...Cancelar_envio_cancela_no_provedor_marca_os_signatarios_e_permite_enviar_de_novo`,
  `...Consulta_periodica_de_reserva_conclui_sem_webhook_e_nao_repete`,
  `...Provedor_fora_do_ar_na_consulta_periodica_nao_derruba_nem_muda_nada`; VIT `useAssinaturaApi.spec.ts`. A tela da aba
  **Assinatura** não tem e2e (**manual**).

#### PRO-32 Conclusão: todos assinam, a proposta é aceita e o PDF assinado vem para o sistema; recusa
- **Objetivo:** fechar o ciclo e proteger o webhook.
- **Pré-condições:** envio do PRO-30; automação opcional com o gatilho "Proposta aprovada".
- **Passos:**
  1. Todos os signatários assinam.
  2. Na proposta, clique em **Baixar PDF assinado**.
  3. Em outro envio, um signatário **recusa** com motivo (Clicksign).
  4. (Técnico) Mande um POST ao endereço do webhook sem o cabeçalho `Content-Hmac`, e outro com um corpo acima de 256 KB.
- **Resultado esperado:** 1: o envio vira "Assinada por todos", aparece "Todos assinaram em ... A proposta foi aceita.", a
  proposta fica **Aceita pelo cliente** (origem "Assinatura eletrônica (Clicksign)") e a automação "Proposta aprovada"
  dispara. 2: baixa o PDF assinado (`... (assinada).pdf`), só quem pode ver a proposta, só da própria empresa. 3: a
  proposta fica **Recusada pelo cliente** com o motivo "Recusada na assinatura eletrônica (Clicksign): ...". 4: 401
  "Assinatura do aviso inválida." (nada é consultado ou alterado) e 413 "Corpo grande demais."; provedor desconhecido,
  404; corpo ilegível, 400. Avisos repetidos ou simultâneos não aceitam duas vezes; uma proposta que o cliente já
  aceitou pelo link conclui o envelope e guarda o PDF sem aceitar de novo.
- **Cobertura automatizada:** INT `AssinaturaEletronicaTests.Todos_assinaram_aceita_a_proposta_guarda_o_pdf_assinado_e_dispara_o_evento`,
  `...Recusa_no_provedor_recusa_a_proposta_com_o_motivo`, `...Webhook_com_assinatura_invalida_ou_ausente_e_recusado_sem_consultar_o_provedor`,
  `...Aviso_repetido_ou_simultaneo_e_a_consulta_periodica_aplicam_uma_vez_so`,
  `...Proposta_ja_aceita_pelo_link_nao_e_aceita_de_novo_mas_o_envelope_conclui_com_o_pdf`,
  `...Download_do_pdf_assinado_exige_a_permissao_de_ver_a_proposta_e_respeita_a_empresa`,
  `AceitePropostasTests.Webhook_de_assinatura_recusa_corpo_acima_de_256_KB` (novo). **Manual:** a assinatura e a recusa
  reais na Clicksign.

#### PRO-33 D4Sign (conta de teste)
- **Objetivo:** validar o segundo provedor, que tem regras diferentes.
- **Pré-condições:** conta de teste na D4Sign (ambiente de demonstração/sandbox); `App:UrlPublica` pública, **obrigatória
  aqui** (a D4Sign registra o webhook a cada envio); um cofre na conta.
- **Passos:**
  1. **Obter as credenciais.** No painel da D4Sign, copie o **tokenAPI** e a **cryptKey** da conta de teste e, se quiser,
     o UUID de um cofre. Documentação: <https://docapi.d4sign.com.br/docs/introducao-a-api> (a seção de autenticação diz
     como obter o token e a cryptKey).
  2. Em **Assinatura eletrônica**: **Provedor** D4Sign, **Ambiente** "Teste (sandbox)", **tokenAPI**, **cryptKey** e
     **Cofre (UUID)** (opcional); **Segredo do webhook** é opcional (sem ele vale a cryptKey). Ligue, **Salvar** e **Testar
     conexão**.
  3. **Não** cadastre webhook no painel: o AST registra o webhook de cada documento no envio, usando o endereço
     `{App:UrlPublica}/api/publico/assinatura/d4sign`. Referência:
     <https://ajuda.d4sign.com.br/cadastrar-webhook-em-um-documento-via-api>.
  4. Envie uma proposta para assinatura (PRO-30, passos 5 e 6) e assine pelo e-mail da D4Sign.
  5. Confira a conclusão (PRO-32, passos 1 e 2). Depois peça a um signatário que recuse.
- **Resultado esperado:** "Conexão confirmada."; sem cofre informado o sistema usa o primeiro da conta (conta sem cofre:
  "A conta da D4Sign não tem nenhum cofre. Crie um cofre ou informe o UUID dele na configuração."); a conclusão chega por
  webhook (HMAC calculado sobre o **UUID** do documento) ou pela consulta de 10 minutos; ao assinar todos, a proposta é
  aceita e o PDF assinado baixa. **Limite conhecido:** a recusa de um signatário na D4Sign **não é detectada**: o envio
  continua **Aguardando** até concluir ou ser cancelado (use **Cancelar envio**). Registre o resultado real para o time
  técnico ajustar os campos marcados `CONFERIR`.
- **Cobertura automatizada:** INT (provedor falso) `AssinaturaEletronicaTests.*` e HTTP simulado
  `Assinatura/ProvedoresHttpTests` (cofre, signatários, webhook, status, download, cancelamento, HMAC do UUID).
  **Manual:** conta real (formatos de resposta, e-mail do provedor, download do PDF).

#### PRO-34 Permissões: o vendedor não administra modelos, numeração, regras nem assinatura
- **Objetivo:** só o administrador altera a base da proposta.
- **Pré-condições:** administrador e um vendedor.
- **Passos:** entre como vendedor; tente abrir **Configurações**, criar um modelo de documento, mudar a numeração, criar uma
  regra de aprovação e abrir a configuração da assinatura eletrônica.
- **Resultado esperado:** o vendedor não vê o item Configurações no menu; pela API cada uma dessas ações responde 403. O
  vendedor continua criando, editando, revisando, duplicando e enviando propostas dentro do escopo do perfil, e decidindo
  aprovações em que é aprovador. Módulos desligados na empresa ou no perfil (Propostas, Aprovações) dão 403.
- **Cobertura automatizada:** INT `AceitePropostasTests.Vendedor_nao_cria_modelo_de_documento_nem_muda_a_numeracao`,
  `AceiteAprovacoesTests.Vendedor_nao_cadastra_regra_de_aprovacao`,
  `AssinaturaEletronicaTests.Configuracao_guarda_cifrado_nunca_devolve_segredo_e_so_o_administrador_acessa` (403 do
  vendedor), `RotasDePedidosTests` e `ModulosRotasTests` (módulos).

---

## 5. Matriz de cobertura

Legenda: **X** = coberto; **(p)** = parcial; **M** = manual.

| Cenário | Integração | Vitest | E2E | Manual |
|---|:--:|:--:|:--:|:--:|
| PRO-01 Criar proposta | X | | X | |
| PRO-02 Criar documento | X | | X | |
| PRO-03 Numeração | X | | X | |
| PRO-04 Itens, desconto, frete, parcelas | X | X | X | |
| PRO-05 Moeda | X | X | | M (escolha na tela) |
| PRO-06 Kit e partes | X | X | | M (modal) |
| PRO-07 Duplicar | X | | X | |
| PRO-08 Revisar e revisão antiga | X | | X | |
| PRO-09 Comparar revisões | | X | X | |
| PRO-10 Documento gerado | X | | X | |
| PRO-11 Editor do modelo | X | | X | |
| PRO-12 PDF | X | | X | |
| PRO-13 E-mail | X | | X | M (caixa real) |
| PRO-14 WhatsApp, link, rastreio | X | | X | |
| PRO-15 Aceite com assinatura | X | | X | |
| PRO-16 Comprovante no PDF | X | | | |
| PRO-17 Recusa | X | | X | |
| PRO-18 Vencido, antiga, vencimento | X | X | X | |
| PRO-19 Modelos por equipe/funil/tipo | X | | (p) | M (equipes na tela) |
| PRO-20 Pode gerar propostas, tela cheia | X | | X (novo) | |
| PRO-21 Pedido | X (novo) | | | |
| PRO-22 Regra de proposta, níveis | X | | (p) | M (regra de 2 níveis na tela) |
| PRO-23 Rejeição com motivo, reabertura | X | | X (novo) | |
| PRO-24 Negócio só ganha aprovado | X | | X | |
| PRO-25 Aprovador, E/OU, ordem, alerta | X (novo) | | (p) | M (montar condições) |
| PRO-26 Cadastrar, duplicar, excluir regra | X | | (p) | |
| PRO-27 E-mails da aprovação | X | | | M (caixa real) |
| PRO-28 Tela Aprovações | X (novo) | X (novo) | X (novo) | M (atualização de 60 s) |
| PRO-29 Configurar assinatura | X | | X (novo) | M (Testar conexão) |
| PRO-30 Enviar para assinatura | X (provedor falso) | | | M (conta real) |
| PRO-31 Situação, cancelar, consulta | X (provedor falso) | X | | M (conta real, aba Assinatura) |
| PRO-32 Conclusão, PDF assinado, recusa, HMAC | X | | | M (conta real) |
| PRO-33 D4Sign | X (provedor falso, HTTP simulado) | | | M (conta real) |
| PRO-34 Permissões | X | | | |

---

## 6. Lacunas e testes adicionados

**Já tinham cobertura automatizada razoável** (qualquer camada, antes deste trabalho): PRO-01 a PRO-04, PRO-06 a PRO-19,
PRO-22, PRO-24, PRO-27, PRO-30 a PRO-33 (estes quatro só com provedor falso) e, em parte, PRO-26 e PRO-34: **27 de 34**.
Sem cobertura razoável: PRO-05 (moeda), PRO-20 (tela), PRO-21 (pedido), PRO-23 (tela), PRO-25 (aprovador, E/OU, ordem,
alerta), PRO-28 (tela Aprovações) e PRO-29 (tela da configuração): **7 de 34**.

**Depois**: os 34 cenários têm algum teste automatizado dos pontos que dá para automatizar. Os cenários PRO-30 a PRO-33 e
partes de outros continuam **também manuais**, porque dependem de conta real, da caixa de e-mail real ou de tela sem
e2e (coluna Manual da matriz).

**Testes adicionados** (todos em arquivos novos):

1. `tests/AST.Comercial.Tests/Integracao/AceiteAprovacoesTests.cs`, **10 testes de integração**:
   `Regra_de_alerta_nunca_gera_solicitacao_e_nao_exige_nivel`,
   `Aprovador_por_perfil_decide_e_administrador_decide_fora_da_alcada`,
   `Grupos_sao_OU_filtros_do_grupo_sao_E_e_a_primeira_regra_por_ordem_vale`,
   `Desativar_a_regra_cancela_o_pedido_em_andamento_e_excluir_com_historico_e_recusado`,
   `Trocar_o_responsavel_do_negocio_aprovado_reabre_a_aprovacao`,
   `Abas_solicitadas_e_historico_mostram_o_pedido_e_a_decisao`,
   `Quem_pediu_e_avisado_da_aprovacao_so_no_fim_e_nunca_de_decisao_propria`,
   `Cadastro_da_regra_recusa_dados_incompletos_com_mensagem_clara`,
   `Vendedor_nao_cadastra_regra_de_aprovacao`,
   `Proposta_aprovada_volta_para_aprovacao_ao_mudar_o_valor_e_enquanto_nao_aprovar_nao_sai_por_email`.
2. `tests/AST.Comercial.Tests/Integracao/AceitePropostasTests.cs`, **5 testes de integração**:
   `Pedido_so_sai_de_proposta_aprovada_ou_aceita_uma_vez_e_nunca_de_documento`,
   `Proposta_pode_nascer_sem_negocio_e_ganha_codigo_e_cliente`,
   `Documento_gerado_usa_o_simbolo_da_moeda_da_proposta`,
   `Vendedor_nao_cria_modelo_de_documento_nem_muda_a_numeracao`,
   `Webhook_de_assinatura_recusa_corpo_acima_de_256_KB`.
3. `AST.Comercial.Web/src/composables/__tests__/aceitePropostaTotais.spec.ts`, **8 testes vitest**: total da linha,
   arredondamento, total da proposta com desconto e frete, moeda, helpers da tela Aprovações.
4. `AST.Comercial.Web/e2e/aceite-propostas.e2e.ts`, **3 e2e novos** (o integrador precisa rodar; ver abaixo).

**Bug encontrado e corrigido.** `POST /api/pedidos/de-proposta` gerava pedido a partir de um **Documento** (contrato,
termo): só a tela escondia o botão, e o plano diz que "Documento não gera pedido". Correção mínima em
`Application/Servicos/PedidoServico.cs` (`GerarDePropostaAsync`): documento responde 422 `Um documento não gera pedido.`
O teste `AceitePropostasTests.Pedido_so_sai_de_proposta_aprovada_ou_aceita_uma_vez_e_nunca_de_documento` reproduziu o erro
antes da correção (veio 200) e passa depois.

**Continua manual, e por quê:**

- Assinatura real na Clicksign e na D4Sign (PRO-30 a PRO-33): exige conta e endereço público.
- Chegada de e-mail em caixa real (PRO-13 e PRO-27): depende do SES e do provedor de e-mail do cliente.
- Modal de partes do kit, escolha de equipes no editor do modelo, montagem de regras de dois níveis com várias condições,
  aba **Assinatura** da proposta e atualização automática de 60 s da tela Aprovações: sem e2e (limite de 3 e2e por área; os
  três escolhidos cobrem a tela Aprovações, o funil e a configuração da assinatura).
- PDF: os testes exigem Chromium na máquina de teste; sem ele os testes de PDF não rodam.

**E2E novos que o integrador precisa rodar** (`AST.Comercial.Web/e2e/aceite-propostas.e2e.ts`):

1. "aprovador rejeita a proposta com motivo e ela vai para o Histórico": cria cliente, regra e proposta pela API, rejeita
   em **Aprovações** (valida "Informe o motivo da rejeição." e o toast "Proposta rejeitada.") e confere o **Histórico**.
2. "funil sem "Permitir gerar propostas" esconde Nova proposta, e o funil em tela cheia mostra Sair": confere o 422 do
   servidor, a ausência de **Nova proposta** e o botão **Sair** (seletor `button.sair-tela-cheia`).
3. "administrador vê os campos de cada provedor de assinatura eletrônica e salva a configuração": alterna Clicksign e
   D4Sign e salva desligado. Não faz chamada ao provedor.
   Pontos de atenção na execução: os seletores `getByRole('region', { name: 'Assinatura eletrônica' })`,
   `getByRole('article', { name: /Aprovação da proposta/ })` e o rótulo `getByLabel(/^Cofre/)` foram conferidos só no
   código dos componentes, não executados.

---

## 7. Pendências, riscos e divergências entre docs e código

**Divergências encontradas** (o comportamento real é o descrito neste documento):

1. **Documento gerava pedido pela API** (corrigido, seção 6). O plano e o guia diziam que não.
2. **DocuSign** aparece em `docs/propostas-plano.md` e em `paridade-configuracao-ploomes.md` (item da assinatura marcado
   como feito) como se estivesse coberto. Só Clicksign e D4Sign existem.
3. **Menu**: os docs citam "Configurações > Integrações > Assinatura eletrônica" como se fosse um item de menu próprio. A
   seção fica dentro de **Integrações e aplicativos**.
4. **Listas de preço não tocam propostas.** Não há leitura de lista de preço no código de propostas; o preço sugerido por
   lista vale nos itens do **negócio** (e no preço do kit pela soma das partes). O item da proposta usa o valor digitado.
5. **Tipos de regra**: a tela diz que **Bloqueio** "bloqueia o compartilhamento" e **Controle de alçada** "exige a
   aprovação dos níveis", mas no código os dois fazem o mesmo; o bloqueio de envio de proposta depende só do status da
   aprovação. **Alerta** não tem nenhum efeito (não há "aviso" que mostre a mensagem sem pedir aprovação).
6. **Rótulo "Mensagem ao solicitante (opcional)"**: a mensagem aparece como pendência no negócio e no e-mail dos
   aprovadores, não nas telas da proposta. O texto da tela de administração dos fluxos (`AdminView`) cita só proposta
   ("Quem aprova propostas e em que condições (desconto, valor)"), embora negócio também seja suportado.
7. **HMAC da D4Sign**: o código usa o UUID do documento e a `cryptKey`; os provedores falsos dos testes de integração
   usam o HMAC do corpo para os dois. O adaptador real é coberto pelos testes de HTTP simulado, mas o fluxo completo da
   D4Sign no servidor de teste não exercita o HMAC real.
8. **Aceite sem assinatura**: o guia diz que o aceite guarda a assinatura desenhada. A tela do link a exige, mas o
   servidor aceita o aceite sem ela (o teste antigo `Cliente_aceita_pelo_link_e_nao_responde_duas_vezes` aceita sem
   assinatura). Decisão do dono: exigir no servidor ou manter.
9. **`HANDOFF.md`** diz que `App:UrlPublica` é para o webhook da D4Sign; ela também compõe o endereço do webhook mostrado
   para a Clicksign (aí só informativo, o cadastro é manual) e os links dos e-mails de proposta e de aprovação.
10. `docs/propostas-plano.md` e `propostas-guia.md` ainda dizem que a ação "Enviar e-mail" das automações está desligada;
    ela foi implementada no lote 1 (`docs/resumo-fases.md`).

**Riscos e pendências da área:**

- **Contas reais**: nenhum adaptador de assinatura foi exercitado contra a Clicksign ou a D4Sign reais; vários campos estão
  marcados `CONFERIR` no código. É o principal risco de aceite e depende dos cenários PRO-30 a PRO-33.
- **D4Sign sem detecção de recusa** (seção 2.4).
- **Envio duplicado simultâneo** para assinatura: sem índice único; dois cliques ao mesmo tempo podem criar dois envelopes.
- **Credenciais perdidas sem `DataProtection:Pasta`** persistente: a assinatura e o MFA deixam de funcionar a cada publicação
  ("As credenciais guardadas não puderam ser lidas...").
- **Webhook e `App:UrlPublica`**: sem URL pública HTTPS a D4Sign não registra webhook e a conclusão depende da consulta
  de 10 minutos; a Clicksign precisa do endereço cadastrado à mão.
- **Consulta periódica**: o intervalo real é 10 minutos mais a duração do ciclo (o laço também cuida do vencimento de
  propostas e do prazo de etapa dos negócios). Envelopes de uma empresa sem credencial ficam sem atualizar.
- **PDF depende de Chromium** no servidor; sem ele o PDF, o comprovante e o envio para assinatura respondem 503.
- **Corrida ao revisar**: `PropostasRevisoesTests.Revisoes_simultaneas_geram_uma_so` falhou uma vez na execução completa
  deste aceite, com os outros agentes rodando testes ao mesmo tempo, e passou 6 de 6 quando a classe rodou sozinha (duas das quatro chamadas simultâneas a **Revisar** devolveram 201). A causa provável está em
  `PropostaServico.Revisoes.cs` (`RevisarAsync`): a checagem de "revisão atual" e o cálculo da próxima revisão acontecem
  antes da transação, então uma chamada que começou antes do commit da outra pode criar a revisão 3. O índice único só
  barra números iguais. Não foi alterado (fora do escopo); na prática exige dois cliques quase simultâneos.
- **Limite de PDFs simultâneos** (2) e cache de 10 minutos: picos de geração enfileiram.
- **IP do aceite** só é real com os cabeçalhos do balanceador configurados.
- **Pedidos** (módulo pausado): a regra "só de proposta aprovada ou aceita" está testada, mas a tela de pedidos não faz
  parte deste aceite.
- **Seletores dos e2e novos** conferidos só no código (não foi possível rodar Playwright neste ambiente).
