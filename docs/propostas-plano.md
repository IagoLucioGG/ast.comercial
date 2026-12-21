# Propostas e documentos: estudo e plano

Frente separada da paridade de configuração. Objetivo: a proposta do AST Comercial igual ou melhor que a da Ploomes.
Atualizado a cada fase entregue.

## Como os registros se ligam

```
Cliente (empresa)
 ├── Contatos (pessoas)
 └── Negócios  (o "contato de venda" da Ploomes: a oportunidade)
      └── Propostas (cada uma com suas revisões: 252-1, 252-2, ...)
           ├── Seções do documento (geradas do modelo, editáveis na proposta)
           ├── Listas de produtos (ex.: "Produtos" e "Serviços", cada uma com subtotal)
           ├── Parcelas
           └── Destinatário (contato do cliente)
```

- Um cliente tem vários negócios; um negócio tem várias propostas; uma proposta tem várias revisões.
- Na Ploomes, proposta, venda e documento são o mesmo tipo de registro gerado por modelo. Aqui a proposta ganha um
  **tipo** (Proposta ou Documento, ex.: contrato). Documento é uma proposta sem a parte comercial obrigatória
  (produtos e parcelas opcionais). A venda (pedido) fica de fora por enquanto, como combinado.

## O que já existe

- Proposta ligada a negócio e cliente; abas "Propostas" no negócio e no cliente.
- Itens com desconto, frete, parcelas, recálculo do total no servidor.
- Aprovação com níveis (fluxos), bloqueio de envio até aprovar.
- Link público seguro com aceite (nome, e-mail, IP) e recusa com motivo.
- Modelos de documento com seções, editor visual, painel de campos e importação do modelo da Ploomes.
- Campos personalizados e formulário de proposta; eventos para automação; gerar pedido a partir da proposta.

## O que falta (comparado à Ploomes)

| Recurso | Ploomes | AST hoje |
|---|---|---|
| Código sequencial por empresa (editável) | Sim | Número = id, gerado pela tela |
| Revisões ("Revisar" gera 252-2; "Editar" sobrescreve) | Sim | Campos existem, sem uso |
| Documento gerado do modelo e gravado na proposta | Sim | Só pré-visualização, nada é gravado |
| Campos do modelo `[Cliente.Nome]`, contato, negócio, proposta, produtos, empresa | Sim | Só proposta, cliente e empresa, sem formatação |
| Tabela de produtos no modelo, várias listas com subtotal | Sim | Não |
| Cabeçalho, rodapé, margens, quebra de página por seção | Sim | Campos existem, sem uso |
| Exportar PDF | Sim | Não |
| Compartilhar por link, PDF, e-mail, WhatsApp | Sim | Só link |
| Assinatura (app e integrações Clicksign, D4Sign, DocuSign) | Sim | Não |
| Destinatário (contato) | Sim | Não |
| Duplicar proposta | Sim | Não |
| Modelo padrão; modelos por equipe e por funil | Sim | Padrão existe; equipe e funil não |
| Proposta expirada (evento) | Sim | Sem emissor |

## Onde vamos além da Ploomes

- Rastreio de abertura do link: quantas vezes e quando o cliente abriu, com aviso ao vendedor na primeira abertura.
- Comparar duas revisões lado a lado (o que mudou em itens, valores e condições).
- Aceite no link com assinatura desenhada na tela (celular ou mouse), sem depender de integração paga.
- Validade com aviso automático ao vendedor antes de vencer e evento "proposta expirada" para automações.
- Pré-visualização ao vivo enquanto edita itens e condições.

## Decisões

- Proposta e documento no mesmo cadastro, com o campo **tipo** (Proposta ou Documento).
- Código com **prefixo** configurável por empresa e por tipo (padrão `PRO` e `DOC`), número sequencial por empresa e
  tipo, e a revisão depois do hífen: `PRO-252-1`. O prefixo fica gravado na proposta (mudar o prefixo depois não muda
  o código de quem já foi enviado).
- O documento continua sendo **HTML com campos** (mesma premissa da Ploomes), com uma implementação melhor: campos
  com formatação, condicionais, repetição por item, várias listas de produtos, cabeçalho, rodapé e margens por seção,
  e o documento gravado na proposta (fase P3). A forma de gerar o PDF é decidida na fase P4.

## Fases

Cada fase fecha com testes de integração e de tela, documentação e commit local.

| Fase | Entrega |
|---|---|
| P1. Base | Tipo (Proposta/Documento), destinatário (contato), modelo usado, código sequencial por empresa no servidor (único, editável), duplicar proposta |
| P2. Revisões | "Revisar" cria a revisão seguinte (252-2) copiando itens, seções e parcelas; só a última vale para totais e relatórios; painel de revisões; comparar revisões |
| P3. Documento | Gerar o documento a partir do modelo e gravar na proposta; motor de campos completo (contato, negócio, usuário, formatação de moeda e data, condicionais, tabela de produtos repetida por item, várias listas com subtotal); cabeçalho, rodapé e margens; o link público mostra o documento |
| P4. PDF | Exportar PDF fiel ao documento (cabeçalho, rodapé, paginação, quebra por seção) |
| P5. Envio e aceite | Enviar por e-mail (SMTP configurável) e WhatsApp (link); rastreio de abertura; aceite com assinatura desenhada; aviso e evento de vencimento |
| P6. Modelos | Modelos por equipe e por funil, modelo padrão por funil, campos do documento por modelo |

## Andamento

### P1. Base ✅ (commit `9f865c5`)

- **Tipo**: `Proposta.Tipo` (Proposta ou Documento), escolhido na criação e fixo depois. Documento não gera pedido.
- **Código** `PREFIXO-NÚMERO-REVISÃO` (ex.: `PRO-252-1`):
  - número sequencial por empresa e tipo, na tabela `NumeracaoProposta`, alocado no servidor com
    `UPDATE ... RETURNING` (duas criações ao mesmo tempo não pegam o mesmo número);
  - índice único `(EmpresaId, Tipo, Numero, Revisao)` fora dos modelos;
  - o número pode ser trocado à mão (409 se repetir; a sequência acompanha). Tipo, prefixo e revisão não mudam por edição;
  - prefixo e próximo número em Configurações > Propostas e vendas > Numeração de propostas (só admin,
    `api/numeracao-propostas`). O prefixo fica gravado em cada proposta.
- **Destinatário**: `PessoaContatoId`, contato do cliente da proposta (validado no servidor). Trocar o cliente limpa o
  destinatário. O negócio preenche o cliente; negócio de outro cliente é recusado.
- **Modelo usado**: `ModeloDocumentoId` (modelo de proposta). O modelo padrão vem escolhido na criação.
- **Duplicar**: `POST odata/Propostas({id})/Duplicar` copia condições, itens, seções, parcelas, documento e campos
  personalizados (da proposta e dos itens), com número novo, revisão 1, sem aprovação e sem link. Aceita `NegocioId`
  para mandar a cópia a outro negócio.
- **Migração** `PropostasTipoCodigoDestinatario`: propostas antigas ficam com revisão 1, prefixo `PRO` e número igual
  ao id quando não tinham; números repetidos são renumerados depois do maior da empresa.
- **Testes**: `PropostasBaseTests` (7 de integração) e `e2e/propostas-codigo.e2e.ts` (3 de tela).
  Totais: back 388, ponta a ponta 77, vitest 76.

### P2. Revisões ✅ (commit `e2d371e`)

- **Revisar**: `POST odata/Propostas({id})/Revisar` cria a revisão seguinte (`PRO-252-1` → `PRO-252-2`) com o mesmo
  número, copiando condições, itens, seções, parcelas, documento e campos personalizados. A nova nasce sem aprovação,
  sem link e aguardando resposta, e passa pelos fluxos de aprovação como qualquer proposta.
  - Só se revisa a partir da revisão atual. Duas revisões ao mesmo tempo: o índice único barra a segunda (409).
  - A aprovação em andamento da revisão anterior é cancelada ("a proposta foi revisada").
  - Não dispara o gatilho "Proposta criada" das automações (é a mesma proposta, em nova versão).
- **Só a última vale**: revisões antigas ficam só para consulta. O servidor recusa (422) editar, mexer em itens,
  seções, parcelas e campos, recalcular, compartilhar, aprovar, gerar pedido, revisar e excluir uma revisão antiga.
  Automações ignoram revisões antigas. Duplicar uma revisão antiga é permitido (começa uma proposta nova).
- **Número fixo**: depois que há revisões, o número não muda mais (todas compartilham o mesmo).
- **Excluir a revisão atual** devolve a vez para a anterior. A revisão excluída continua ocupando o número dela.
- **Link público antigo**: continua abrindo, avisa qual revisão substituiu e não aceita resposta.
- **Totais e listas**: relatórios, metas (propostas aprovadas), lista de propostas, propostas do negócio e do cliente,
  propostas do produto, busca global e seletor de referência de fórmulas contam só a revisão atual (indicadores,
  painel inicial e o Ast já contavam).
- **Tela**: botão Revisar; aba Revisões (código, data, responsável, valor, aprovação, resposta, abrir); comparar duas
  revisões (condições, itens incluídos, removidos e alterados, parcelas); aviso na revisão antiga com link para a atual
  e tudo travado.
- **Testes**: `PropostasRevisoesTests` (6 de integração), `compararRevisoes.spec.ts` (6 unitários) e
  `e2e/propostas-revisoes.e2e.ts` (3 de tela). Totais: back 394, vitest 82, ponta a ponta 80.

### P3. Documento ✅ (commit `877f6c4`)

- **Motor novo** (`Application/Documentos/MotorDocumento.cs`, com AngleSharp). Antes, só `<field key>` era trocado:
  o editor gravava `path` e os modelos importados da Ploomes tinham texto `$proposta.Campo`, então quase nada era
  preenchido. Agora o motor aceita as três formas:
  - `<field path="$proposta.Valor" format="extenso">` (editor);
  - `<field format="d">[Proposta.Data]</field>` (HTML da Ploomes);
  - texto `$proposta.Data de validade` ou `$proposta.Valor|extenso` (modelos importados). O nome pode ter espaços e
    acentos; vale o maior trecho que é um campo.
- **Dados**: proposta (código, subtotal, validade, responsável, destinatário...), cliente, contato destinatário,
  negócio (etapa, funil), responsável (sem senha nem token), sua empresa (logo), itens com o produto, blocos (seções de
  produtos, com subtotal; itens sem seção entram num bloco final), parcelas, `$hoje` e campos personalizados de
  proposta, cliente, contato, negócio, item e produto. Nomes da Ploomes têm apelidos (validade, CNPJ, valor unitário...).
- **Formatos**: moeda, data, data e hora, número, decimal, percentual, **por extenso** (reais e centavos),
  maiúsculas, minúsculas. Sem formato, vale o tipo do campo.
- **Estrutura**: `data-each="itens|blocos|parcelas"` repete o elemento (linhas de tabela, blocos com seus itens),
  com `data-filter` opcional; `data-if="expressão"` mostra só se for verdadeiro (mesma linguagem das fórmulas).
- **Avisos**: campo que não existe, campo fora da repetição, condição com erro e formato desconhecido aparecem na
  pré-visualização. O campo desconhecido sai do documento (o marcador nunca chega ao cliente).
- **Segurança**: valores entram sempre como texto. Scripts, iframes, formulários, eventos `on*` e links
  `javascript:` saem do resultado. O documento continua num iframe com sandbox.
- **Página**: cabeçalho, rodapé, margens (mm) e quebra de página entre seções no modelo (migração
  `DocumentoModeloLayout`). Página A4 com `@page` (vale na impressão e no PDF da P4).
- **Gravado na proposta**: "Gerar e salvar" grava o documento (`DocumentoGeradoEm`). Compartilhar gera de novo
  enquanto o cliente não respondeu. Depois da resposta, o documento respondido não muda (para mudar, revise).
  "Desatualizado" compara o documento salvo com o que o modelo geraria agora. PATCH não altera o documento.
  Revisão antiga só mostra o salvo.
- **Tela**: aba Documento com escolha do modelo (padrão da empresa), pré-visualização com avisos, documento salvo,
  situação e "Gerar e salvar". Editor do modelo com catálogo de campos do servidor (busca e formato), blocos prontos
  (tabela de itens, itens por bloco, parcelas, valor por extenso, condição, data de hoje, quebra de página), abas
  Cabeçalho e Rodapé, margens e pré-visualização com uma proposta real.
- **Link público**: mostra a página gerada.
- **Testes**: `MotorDocumentoTests` (18 unitários, inclusive o HTML real da Ploomes), `PropostasDocumentoTests`
  (5 de integração, inclusive "todo campo do catálogo é preenchido") e `e2e/propostas-documento.e2e.ts` (2 de tela).
  Totais: back 417, vitest 82, ponta a ponta 82.

### P4. PDF ✅ (commit `9a54efa`)

- **Decisão**: PDF pelo navegador no servidor (Chromium headless via PuppeteerSharp), igual ao que se vê na tela.
  Caminho do navegador: `Pdf:Chromium` na configuração ou variável `AST_CHROMIUM`; sem isso, o servidor procura
  Chrome, Edge ou Chromium nos lugares comuns (Windows, Linux, macOS). Sem navegador, o PDF responde 503 com o motivo.
  Em servidor Linux: instalar o pacote `chromium` (o gerador já usa `--no-sandbox` e `--disable-dev-shm-usage`).
- **Página**: A4 com as margens do modelo. Cabeçalho e rodapé repetem em toda página (modelos de cabeçalho/rodapé
  do Chromium), com "Página N de M" opcional. Alturas reservadas para cabeçalho e rodapé e a numeração ficam no
  modelo (aba Página do editor; migração `ModeloPdfCabecalhoRodape`). Seções começam em página nova (quando marcado).
- **Endpoints**: `GET odata/Propostas({id})/Pdf` (equipe: documento salvo ou, sem ele, gerado com o modelo, sem gravar)
  e `GET api/publico/propostas/{chave}/pdf` (cliente, só o documento compartilhado). Nome do arquivo
  `PRO-252-1 - Título.pdf`.
- **Segurança**: JavaScript desligado na página do PDF. Imagens, fontes e CSS externos passam pelo nosso cliente HTTP,
  que só conecta em endereço público (checado no IP real da conexão, contra SSRF e DNS rebinding), com limite de 5 MB
  e 10 s por recurso. Imagens do cabeçalho/rodapé entram embutidas. No máximo 2 PDFs ao mesmo tempo, 45 s por PDF,
  cache de 10 minutos pelo conteúdo. Um navegador por processo, reaberto se cair.
- **Tela**: "Baixar PDF" na aba Documento da proposta e no link do cliente.
- **Testes**: `PropostasPdfTests` (16: PDF da equipe com uma página por seção e nome pelo código, cache, link público,
  proposta sem modelo, bloqueio de endereços internos) e o e2e de documento baixando o PDF pela equipe e pelo cliente.
  Conferência visual: cabeçalho e rodapé repetidos em todas as páginas de uma tabela longa. Totais: back 433,
  vitest 82, ponta a ponta 82.

### P5a. Envio e rastreio ✅ (commit `0ed6032`)

- **E-mail**: botão Enviar na proposta → aba E-mail com para (o e-mail do destinatário já vem), cópia, assunto,
  mensagem e "Anexar o PDF". O e-mail leva a mensagem (como texto, sem HTML do usuário), o botão "Ver a proposta",
  o código e a validade. Responder vai para o responsável da proposta. Até 10 destinatários e 10 cópias, endereços
  validados, quebra de linha no assunto não vira cabeçalho. Falha do servidor de e-mail fica registrada com o motivo.
- **Configuração** (MailKit, SMTP padrão): `Email:Remetente`, `Email:RemetenteNome`, `Email:Smtp:Host|Porta|Seguranca|Usuario|Senha`
  e `App:UrlPublica` (endereço do sistema no link). Desenvolvimento: **Mailpit** local
  (`%LOCALAPPDATA%\AST.Comercial\mailpit\mailpit.exe`, SMTP 127.0.0.1:1025, caixa em http://127.0.0.1:8025).
  Produção (EKS): Amazon SES por SMTP (porta 587, StartTls) com usuário e senha em secret. `Email:Pasta` grava .eml
  (testes de tela). Sem configuração, o envio responde 503 com o motivo.
- **WhatsApp**: aba WhatsApp com o celular do destinatário e a mensagem; abre o `wa.me` com a mensagem e o link.
- **Link**: gera e copia um link com código próprio.
- **Rastreio**: cada envio tem um código no link (`/p/{chave}?e=...`). Cada abertura fica registrada (sem guardar o IP
  em claro); a mesma visita em 30 minutos conta uma vez. A aba **Envios** mostra quando, como, para quem, quem enviou,
  situação, aberturas por envio e as aberturas recentes (navegador e sistema). A primeira abertura dispara o gatilho
  novo **"Proposta visualizada"** nas automações.
- **Enviar = compartilhar**: valem as regras de aprovação e de revisão atual, e o documento é gerado de novo.
- **Link vencido**: antes dava "não encontrada"; agora abre com o aviso "o prazo terminou" e não aceita resposta.
- **Migração** `EnviosAberturasProposta`.
- **Testes**: `PropostasEnvioTests` (6) e `e2e/propostas-envio.e2e.ts` (2). Totais: back 439, vitest 82, ponta a ponta 84.

### P5b. Assinatura e vencimento ✅ (commit `5742daa`)

- **Aceite com assinatura desenhada**: no link, "Aceitar proposta" pede nome, e-mail (opcional) e a assinatura
  (mouse, dedo ou caneta; "Limpar" refaz). O servidor só aceita PNG de até 300 KB.
- **Prova do aceite**: guarda a assinatura, o navegador, o IP (como já fazia), a data e o **SHA-256 do documento que o
  cliente viu**. Nada disso muda por PATCH. A tela da proposta mostra a assinatura, a origem e o início do hash; o link
  mostra "Aceita por ... em ..." com a assinatura.
- **Comprovante no PDF**: proposta aceita ganha uma página final "Comprovante de aceite" (quem, e-mail, data e hora de
  Brasília, IP, navegador, hash do documento e assinatura), no PDF da equipe e no do cliente.
- **Vencimento** (serviço em segundo plano a cada 10 minutos, todas as empresas, só revisão atual sem resposta):
  - **"Proposta vencendo"** (gatilho novo): 3 dias antes da validade;
  - **"Proposta expirada"** (gatilho que existia sem emissor): quando a validade passa;
  - cada evento sai uma vez; mudar a validade faz o aviso valer de novo.
  - A tela da proposta mostra "Vence em N dias" (até 3 dias) ou "Venceu em dd/mm".
- **Migração** `AssinaturaVencimentoProposta`.
- **Testes**: `PropostasAceiteTests` (3: assinatura, navegador e hash; comprovante no PDF; vencendo/expirada sem
  repetir e voltando com validade nova) e o e2e de aceite desenhando a assinatura. Totais: back 442, vitest 82,
  ponta a ponta 84.

### P6. Modelos por equipe e por funil ✅ (commit `aeb9870`)

- **No modelo** (editor → botão **Uso**): "Modelo padrão da empresa", **equipes que usam** (nenhuma = todos),
  **funis em que pode ser usado** (nenhum = todos) e **padrão nos funis**. Migração `ModelosPorEquipeEFunil`
  (listas no modelo; a equipe única antiga foi copiada para a lista).
- **Regras ao salvar**: equipes e funis precisam existir; padrão só em funil permitido; um padrão da empresa e um
  padrão por funil (marcar um tira a marca dos outros).
- **Quem vê**: o vendedor vê os modelos sem equipe e os das equipes dele; o administrador vê todos. Modelo com funis
  só aparece em propostas de negócios desses funis (proposta sem negócio aceita todos).
- **Qual vem escolhido**: o padrão do funil do negócio; sem ele, o padrão da empresa; sem ele, o primeiro disponível.
  Vale na nova proposta (tela e API: proposta criada sem modelo já recebe o padrão), na aba Documento e ao compartilhar.
- **Proteção no servidor**: escolher (criar, editar, pré-visualizar ou gerar) um modelo fora do alcance do usuário ou
  do funil responde 422. O modelo que a proposta já usa continua valendo mesmo que deixe de estar disponível.
- `GET api/modelos-documento/disponiveis?negocioId=|propostaId=` devolve os modelos do usuário com o padrão marcado.
- **Correção**: a nova proposta aberta direto pelo endereço (`/propostas?novo=1`) não carregava os modelos.
- **Testes**: `PropostasModelosTests` (2) e e2e do painel Uso com a nova proposta já vindo com o padrão.
  Totais: back 444, vitest 82, ponta a ponta 85.

## Trilha de propostas concluída (P1 a P6)

Pendências conhecidas da trilha: a ação "Enviar e-mail" das automações continua desligada (o envio existe; falta ligar
a ação); atrás de balanceador (EKS), configurar os cabeçalhos encaminhados para gravar o IP real no aceite; o servidor
precisa de Chromium para o PDF e de `Email:Smtp` (SES) e `App:UrlPublica` configurados.
