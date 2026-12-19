# Propostas: guia de uso

Este guia explica o que existe hoje em propostas, para quem vende, para quem administra e para o cliente. O histórico
técnico de cada fase (decisões, endpoints, testes e commits) está em `docs/propostas-plano.md`.

## Conceitos

- **Proposta e documento** ficam no mesmo cadastro. O campo **Tipo** diz qual é: Proposta comercial ou Documento
  (contrato, termo...). Documento não gera pedido.
- **Código**: `PREFIXO-NÚMERO-REVISÃO`, por exemplo `PRO-252-1`. O número é sequencial por empresa e por tipo. A revisão
  sobe quando a proposta é revisada (`PRO-252-2`).
- **Revisão atual**: só a última revisão vale. As anteriores ficam como histórico, só para consulta.
- **Modelo de documento**: o HTML com campos que vira o documento da proposta (o que o cliente lê e o PDF).
- **Link do cliente**: endereço `/p/...` que o cliente abre sem login para ver, baixar o PDF e responder.

## Para quem vende

### Criar uma proposta
Propostas → **Novo** (ou a partir do negócio). Escolha o tipo, o título e o cliente. O negócio é opcional. Com cliente
escolhido, aparece o **destinatário** (contato do cliente). O **modelo de documento** já vem escolhido: o padrão do funil
do negócio ou, sem ele, o padrão da empresa. Só aparecem os modelos que você pode usar.

### Itens, parcelas e condições
Aba **Itens e pagamento**:
- **Itens**: produto ou descrição, quantidade, preço (com máscara de moeda: os dígitos entram pelos centavos) e
  desconto em %. O total é calculado na hora e conferido pelo servidor. Na revisão antiga os valores aparecem como texto.
- **Parcelas**, logo abaixo dos totais: vencimento, valor e descrição de cada parcela.
- **Resumo / Condições**: desconto geral, frete, forma de pagamento, nº de parcelas, prazo de entrega, validade,
  destinatário, observações e campos personalizados. Clique em **Salvar condições**.

### Documento
Aba **Documento**:
- **Pré-visualização**: o documento montado agora com o modelo escolhido (não grava nada). Avisos do modelo (campo que
  não existe, condição com erro) aparecem acima.
- **Gerar e salvar**: grava o documento na proposta. É ele que o cliente vê. Se a proposta mudar depois, a tela avisa
  que o documento salvo está desatualizado.
- **Baixar PDF**: PDF do documento salvo (ou, sem ele, montado com o modelo).

### Enviar
Botão **Enviar**:
- **E-mail**: o e-mail do destinatário já vem preenchido. Assunto e mensagem também. Pode anexar o PDF. O e-mail leva um
  botão com o link da proposta, e a resposta do cliente vai para o responsável. Para e Cópia são etiquetas: Enter,
  vírgula ou espaço separam os endereços, os contatos do cliente aparecem como sugestão e e-mail inválido fica marcado
  (e não deixa enviar). **Ver como o cliente recebe** mostra o e-mail antes de enviar.
- **WhatsApp**: abre o WhatsApp com o celular do destinatário, a mensagem e o link prontos.
- **Link**: gera um link e copia para colar onde quiser.

Enviar também compartilha a proposta: valem as regras de aprovação, e o documento é gerado de novo enquanto o cliente
não respondeu.

### Cabeçalho da proposta
- Ações à vista: **Enviar** (principal), **Revisar** e, quando liberado, **Gerar pedido**. **Aprovar** e **Rejeitar**
  aparecem à vista só com aprovação pendente.
- Menu **Mais**: **Compartilhar** (gera o link sem enviar; depois vira **Copiar link**), **Duplicar**, **Solicitar
  aprovação** e, sem aprovação pendente, **Aprovar** e **Rejeitar** manuais.
- Faixa de situação abaixo do título: aprovação (só quando há), envio e aberturas ("Enviada há 2 dias · aberta 3 vezes"),
  resposta do cliente e o aviso de validade. O bloco **Aprovação** só aparece quando há aprovação.

### Acompanhar
- Aba **Envios**: quando, como, para quem e por quem cada envio saiu, se falhou (e por quê), e quantas vezes o cliente
  abriu cada um. Mostra também as aberturas recentes (navegador e sistema). Celular aparece como +55 (11) 98765-4321;
  WhatsApp aparece como **Aberto no WhatsApp** e link como **Link copiado** (o sistema não sabe se o vendedor terminou o
  envio). E-mail que falhou tem **Reenviar** (mesmos destinatários, assunto, mensagem e anexo).
- **Resposta do cliente** (aparece depois da resposta): aceita ou recusada, quando, por quem. No aceite, mostra a
  assinatura desenhada, a origem e o início do código do documento aceito.
- No cabeçalho, **Vence hoje**, **Vence amanhã** e **Vence em N dias** aparecem nos últimos 3 dias da validade (dias de
  calendário, horário de Brasília) e **Venceu em dd/mm** depois dela.
- Lista de propostas: código (`PRO-252-1`), título, cliente, valor, validade (com o aviso de vencimento), aprovação,
  resposta do cliente e data de criação.

### Revisar e duplicar
- **Revisar**: cria a próxima revisão com o mesmo número e todo o conteúdo. A anterior fica só para consulta, com um aviso
  e o link para a atual. Aprovação em andamento da anterior é cancelada, e o link antigo do cliente avisa que há uma
  revisão mais nova.
- Aba **Revisões**: todas as revisões, com valor, aprovação e resposta; a aberta aparece como **Você está aqui**. Ao abrir
  a aba, a comparação com a revisão anterior já aparece (condições, itens incluídos, removidos e alterados, parcelas);
  para comparar outras, escolha De e Para e clique em **Comparar**.
- **Duplicar**: nova proposta (número novo), com todo o conteúdo, sem aprovação nem link. Também funciona em revisão antiga.

### Aprovação e pedido
- Se a proposta se enquadra numa regra de aprovação, ela aguarda aprovação e não pode ser compartilhada nem enviada até
  ser aprovada.
- **Gerar pedido** fica liberado quando a proposta está aprovada ou foi aceita pelo cliente.

## Para quem administra

### Numeração
Configurações → Propostas e vendas → **Numeração de propostas**: prefixo e próximo número de propostas e de documentos,
com um só **Salvar** (grava o que mudou). Mudar o prefixo vale para as próximas; as que já existem mantêm o código.

### Modelos de documento
Configurações → Propostas e vendas → **Modelos de documento**: lista com onde cada modelo vale (padrão da empresa,
padrão em funis, equipes e funis) e as ações **Editar**, **Duplicar** (cópia sem a marca de padrão) e **Excluir**.
**Novo modelo** pede nome e descrição e abre o editor; **Importar Ploomes** traz o modelo da Ploomes. No editor:
- **Seções**: cada seção é uma parte do documento (capa, investimento, condições...). Com "Cada seção começa em página
  nova", cada uma começa em página nova no PDF.
- **Cabeçalho e Rodapé**: repetem em toda página do PDF.
- **Campos** (barra lateral): clique para inserir. Escolha antes o formato (moeda, por extenso, data, maiúsculas...).
  Use a busca para achar o campo. Campo sem texto aparece com o nome do campo, e campos escritos como texto
  (`$cliente.Nome`) ficam destacados em amarelo.
- **Blocos** prontos: tabela de itens, itens por bloco (com subtotal), parcelas, valor por extenso, "mostrar só se houver
  desconto", data de hoje e quebra de página.
- A área de edição é uma folha com a largura do A4 e as margens do modelo. Os botões da barra têm dica.
- **Configurações** (gaveta lateral):
  - **Uso**: padrão da empresa, equipes que usam o modelo (nenhuma marcada = todos; sem equipes, há o atalho para
    criar), funis em que pode ser usado e funis em que é o padrão. Marcar como padrão tira a marca dos outros modelos.
  - **Página**: margens em mm, alturas do cabeçalho e do rodapé no PDF e "Numerar páginas".
  - **Seções**: renomear e mudar a ordem (vale na hora).
- **Alterações não salvas** aparece no topo enquanto houver mudança; sair da tela pede confirmação.
- **Pré-visualizar**: salva, monta o modelo com uma proposta real e mostra os avisos. **Baixar PDF de teste** gera o PDF
  com este modelo e a proposta escolhida, sem gravar nada.

#### Como escrever campos no modelo
| Forma | Exemplo | Observação |
|---|---|---|
| Etiqueta do editor | `<field path="$proposta.Valor" format="extenso">` | É o que o editor insere |
| Texto com cifrão | `$cliente.Nome`, `$proposta.Data de validade`, `$proposta.Valor\|extenso` | Aceita nomes com espaço e acento |
| HTML da Ploomes | `<field format="d">[Proposta.Data]</field>` | Modelos exportados da Ploomes funcionam como estão |

Objetos: `$proposta`, `$cliente`, `$contato` (destinatário), `$negocio`, `$usuario` (responsável), `$empresa`, `$hoje`.
Dentro de repetições: `$item` (e `$item.Produto`), `$bloco`, `$parcela`.

Repetir e mostrar se:
- `data-each="itens"` (ou `blocos`, `parcelas`) repete o elemento, por exemplo uma linha de tabela por item.
  `data-filter="$item.Produto.Grupo == 'Serviço'"` filtra.
- `data-if="$proposta.Desconto > 0"` mostra o elemento só se a condição for verdadeira (mesma linguagem das fórmulas).

Formatos: `moeda`, `extenso`, `data`, `datahora`, `numero`, `decimal`, `percentual`, `maiusculas`, `minusculas`.

### Automações
Gatilhos de proposta: Proposta criada, Proposta enviada (primeiro compartilhamento), **Proposta visualizada** (primeira
abertura pelo cliente), Proposta aprovada (aprovação interna ou aceite), Status mudou, **Proposta vencendo** (3 dias antes
da validade, sem resposta) e **Proposta expirada** (validade passou sem resposta).

## Para o cliente (link)
- Vê o logo e o nome da empresa, o contato do responsável, o documento, o valor e a validade. Com documento, os itens
  ficam recolhidos em **Ver itens** (já estão no documento). No celular, os itens viram cartões e o documento ocupa a
  altura do conteúdo, com margem menor.
- Uma barra fixa no rodapé mostra valor, validade e os botões **Baixar PDF**, **Recusar** e **Aceitar proposta**.
- **Aceitar proposta**: nome, e-mail (opcional) e a **assinatura desenhada** (mouse ou dedo). O aceite guarda a assinatura,
  data e hora, origem, navegador e o código (SHA-256) do documento aceito. O PDF da proposta aceita ganha a página
  **Comprovante de aceite**.
- **Recusar**: com motivo opcional.
- Link de revisão antiga avisa que há revisão mais nova e não aceita resposta. Link vencido avisa que o prazo terminou.

## Configuração do servidor
| Configuração | Para quê | Desenvolvimento | Produção (EKS) |
|---|---|---|---|
| `Email:Smtp:Host`, `Porta`, `Seguranca`, `Usuario`, `Senha`; `Email:Remetente`, `RemetenteNome` | Envio de e-mail | Mailpit em 127.0.0.1:1025 (caixa em http://127.0.0.1:8025) | Amazon SES, porta 587, StartTls, credenciais em secret |
| `App:UrlPublica` | Endereço do sistema nos links enviados | http://localhost:5173 | endereço público do sistema |
| `Pdf:Chromium` ou `AST_CHROMIUM` | Navegador para o PDF | Chrome/Edge da máquina (achados sozinhos) | pacote `chromium` na imagem |

Iniciar o Mailpit no Windows de desenvolvimento:
`& "$env:LOCALAPPDATA\AST.Comercial\mailpit\mailpit.exe" --listen 127.0.0.1:8025 --smtp 127.0.0.1:1025`

## Limitações conhecidas
- A ação "Enviar e-mail" das automações ainda está desligada.
- Atrás de balanceador (EKS), configurar os cabeçalhos encaminhados para o aceite gravar o IP real do cliente.
- Melhorias de tela levantadas na revisão: `docs/revisao-ux-propostas.md`.
