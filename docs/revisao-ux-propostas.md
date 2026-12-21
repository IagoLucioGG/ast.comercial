# Revisão de UX: trilha de propostas

Revisão das telas criadas nas fases P1 a P6, feita sobre capturas reais (desktop 1440×900 e celular 390×844, dados de
exemplo) que estão em `docs/revisao-ux/`. Cada item diz o problema, por que importa, a sugestão e o esforço
(P = horas, M = até 1 dia, G = mais de 1 dia).

## Situação
Lote 1 feito (commit 4e622b5): A1, A2, A3, A4, A6, M1, M2, M4, M5 e B6. As capturas 01, 03, 05, 11, 15, 16 e 17 foram
refeitas depois das mudanças; as demais são da revisão original.
- **A1**: lista de modelos com selos (padrão da empresa, padrão em funis, equipes, funis) e Editar, Duplicar, Excluir;
  Novo modelo pede nome e descrição e abre o editor. Novo endpoint `POST odata/ModelosDocumento({id})/Duplicar`.
- **A2**: vencimento em dias de calendário de Brasília ("Vence hoje", "Vence amanhã", "Vence em N dias").
- **A3**: itens como cartões no celular; documento com altura do conteúdo (sem rolagem interna) e, na tela até 640 px,
  margem de 16 px e tabelas largas rolando de lado. O PDF não muda.
- **A4**: sem moeda na proposta, a página do cliente usa a moeda padrão.
- **A5**: não é defeito. Com a janela rolada o menu lateral continua com a altura toda; a faixa branca era da captura de
  página inteira (`fullPage`).
- **A6**: campo sem texto mostra o nome do campo; `$campo` escrito como texto fica destacado (CSS Custom Highlight API,
  sem mexer no HTML); "Código fonte" não quebra mais.
- **M1**: Enviar como principal, Revisar, Gerar pedido só quando liberado, Aprovar/Rejeitar à vista só com aprovação
  pendente; menu **Mais** com Compartilhar/Copiar link, Duplicar, Solicitar aprovação e aprovação manual.
- **M2**: faixa de situação (aprovação só se houver, envio e aberturas, resposta, validade); bloco Aprovação só com
  aprovação; Resposta do cliente só depois da resposta; link em linha compacta.
- **M4**: barra fixa com valor, validade, Baixar PDF, Recusar e Aceitar; itens recolhidos quando há documento; selo
  "Aguardando sua resposta"; logo (só http/https) e contato do responsável.
- **M5**: colunas Código, Título, Cliente, Valor, Validade (com aviso), Aprovação, Resposta, Criada em; "1 registro".
  Responsável ficou de fora: a proposta não tem essa navegação no OData.

Lote 2 feito (commit 1644bc1): M3, M6, M7, M8, M9, M10 e B1 a B5. Com isso, todos os itens da revisão estão feitos.
As capturas 03, 04, 06, 07, 08, 10, 11, 12 e 14 foram refeitas, e `08b-modal-enviar-previa.png` é nova.
- **M3**: Itens e Parcelas viraram a aba **Itens e pagamento** (itens, totais e parcelas). Envios e a resposta do
  cliente não foram juntados: a resposta já fica à vista acima das abas (M2), então a aba Envios continua só com os
  envios. Ficaram 5 abas.
- **M6**: preço dos itens e valor das parcelas com máscara de moeda (CampoMoeda, com o símbolo) e "%" no desconto; na
  revisão antiga, itens e valores das parcelas como texto.
- **M7**: celular como +55 (11) 98765-4321; "Aberto no WhatsApp" e "Link copiado"; **Reenviar** no e-mail que falhou
  (`POST odata/Propostas({id})/Reenviar`, com os dados gravados no envio).
- **M8**: "Você está aqui" e a comparação com a revisão anterior já aparece ao abrir a aba.
- **M9**: gaveta **Configurações** (Uso, Página e Seções, com renomear e ordenar); aviso de alterações não salvas e
  confirmação ao sair; folha A4 com as margens do modelo; dicas nos botões da barra; textos da barra lateral maiores;
  atalho para criar equipes. Arrastar seções ficou como botões subir/descer.
- **M10**: Para e Cópia em etiquetas, com sugestão dos contatos do cliente e validação de cada endereço;
  **Ver como o cliente recebe**.
- **B1**: modal Enviar com **Cancelar** (vira **Fechar** depois de gerar o link), como a Nova proposta.
- **B2**: ícones com `aria-hidden` nas telas de propostas, modelos e aprovação de proposta.
- **B3**: numeração com um só **Salvar**, que grava só o tipo alterado.
- **B4**: Destinatário com o mesmo estilo dos outros campos.
- **B5**: **Baixar PDF de teste** na pré-visualização do editor (`GET odata/Propostas({id})/Pdf?modeloId=`, sem gravar).
- **B6**: feito no lote 1 (altura do conteúdo).

## Resumo

| Prioridade | Quantidade | O que são |
|---|---|---|
| Alta | 6 | Erros visíveis ou que impedem uma tarefa |
| Média | 10 | Atrito no uso diário, decisões de tela |
| Baixa | 6 | Acabamento e consistência |

Sugestão de primeiro lote: todos os de prioridade alta e os médios M1, M2, M4 e M5 (cabeçalho da proposta, página do
cliente e lista). São os que o vendedor e o cliente veem todo dia.

## Prioridade alta

**A1. Não dá para excluir um modelo de documento pela tela.** (`15-admin-modelos.png`)
Clicar num modelo abre o editor; o botão de excluir só existe no painel da direita, que depende de um modelo
"selecionado" que nunca é selecionado. O painel fica sempre em "Selecione um modelo para editar".
Sugestão: trocar a tela por uma lista de modelos com ações por linha (Editar, Duplicar, Excluir) e selos (Padrão,
equipes, funis). Esforço M.

**A2. "Vence em N dias" conta errado.** (`03-detalhe-itens.png`: validade 21/12, hoje 19/12, mostra "Vence em 3 dias")
O cálculo arredonda para cima a diferença em horas. Sugestão: contar dias de calendário no fuso de Brasília
("Vence amanhã", "Vence em 2 dias", "Vence hoje"). Esforço P.

**A3. Página do cliente no celular: total dos itens some e o documento fica apertado.** (`16-publica-celular.png`,
`17-publica-celular-aceite.png`)
A tabela de itens corta as colunas Desconto e Total, sem indicação de rolagem. O documento mantém margens de A4 (15 mm) numa
tela de 390 px, o título quebra em 3 linhas, a tabela do documento corta a coluna Total e há rolagem dentro de rolagem
(o documento tem altura fixa).
Sugestão: no celular, itens como cartões (descrição, qtd × preço, total) e o documento com margem reduzida e altura
automática (sem rolagem interna). Esforço M.

**A4. Valor sem "R$" na página do cliente.** (`16-publica-desktop.png`: "24.400,00")
Proposta sem moeda escolhida mostra só o número. Sugestão: usar a moeda padrão da empresa quando a proposta não tem
moeda (no servidor). Esforço P.

**A5. Menu lateral não acompanha páginas longas.** (`05-detalhe-documento.png`, `03-detalhe-itens.png`)
Ao rolar, o fundo escuro do menu termina e aparece uma faixa branca embaixo. Sugestão: menu com altura total e fixo
(rolagem só no conteúdo). Esforço P.

**A6. Editor de modelo: campos sem rótulo aparecem como uma pílula vazia, e campos em texto não se destacam.**
(`11-editor-modelo.png`: o título é uma pílula verde vazia; `$cliente.Nome` aparece como texto comum)
Quem edita não distingue o que é campo do que é texto. Sugestão: pílula sempre com o nome do campo (tirado do caminho
quando não há rótulo) e destaque dos `$campo` escritos como texto. Esforço M.

## Prioridade média

**M1. Cabeçalho da proposta com ações demais e dois botões principais.** (`03-detalhe-itens.png`)
São 7 botões (Aprovar, Rejeitar, Compartilhar, Enviar, Revisar, Duplicar, Gerar pedido); Compartilhar e Enviar têm o
mesmo peso. Aprovar e Rejeitar aparecem mesmo com "Sem aprovação necessária". Gerar pedido aparece desativado sem dizer
por quê na tela.
Sugestão: **Enviar** como ação principal (o "Link" do Enviar já cobre o Compartilhar); Revisar e Gerar pedido como
secundárias; Duplicar e Compartilhar num menu "Mais"; Aprovar e Rejeitar só quando houver aprovação pendente para quem
decide; motivo do Gerar pedido desativado visível. Esforço M.

**M2. Blocos "Aprovação" e "Resposta do cliente" ocupam meia tela sem informação.** (`03-detalhe-itens.png`)
Sem fluxo de aprovação e sem resposta, são dois cartões largos dizendo que não há nada. A barra do link mostra o
endereço cru (`http://localhost:5174/p/...`).
Sugestão: uma faixa de situação compacta abaixo do título (aprovação · enviada há 2 dias · aberta 3 vezes · aguardando
resposta), que se abre em detalhe só quando há algo (pendência, aceite com assinatura, recusa com motivo). O link vai para
o Enviar → Link. Esforço M.

**M3. Abas demais na proposta.** (`03-detalhe-itens.png`: Itens, Parcelas, Resumo/Condições, Documento, Envios, Revisões)
Sugestão: juntar Itens e Parcelas ("Itens e pagamento"), e Envios com a resposta do cliente ("Cliente"). Esforço M.

**M4. Página do cliente: ação de aceitar só no fim e itens repetidos.** (`16-publica-desktop.png`)
O cliente rola o documento inteiro até achar "Aceitar proposta". A tabela de itens aparece duas vezes (no resumo e no
documento). O selo "Aguardando" é linguagem interna. Não há logo nem contato da empresa.
Sugestão: barra fixa com valor, validade e os botões Aceitar / Recusar / Baixar PDF; quando há documento, mostrar só o
documento (itens ficam nele); selo "Aguardando sua resposta"; logo e contato do responsável no topo. Esforço M.

**M5. Lista de propostas pouco informativa.** (`01-lista-propostas.png`)
Rev. e Nº em colunas separadas em vez do código `PRO-1-2`; Status mostra "-" quando não há aprovação; faltam Cliente e
Validade; "1 registros"; o círculo com a inicial do título não acrescenta nada.
Sugestão: colunas Código, Título, Cliente, Valor, Validade (com "vence em"), Aprovação (vazia sem fluxo), Resposta,
Responsável; "1 registro". Esforço P.

**M6. Itens: preço sem formato de moeda; revisão antiga parece editável.** (`03-detalhe-itens.png`, `10-revisao-antiga.png`)
Preço aparece "1250" e desconto "10" sem "%"; na revisão antiga os campos estão desativados mas iguais aos editáveis.
Sugestão: máscara de moeda no preço (como o CampoMoeda já usado em outras telas) e "%" no desconto; na revisão antiga,
mostrar os valores como texto. Esforço M.

**M7. Envios: telefone cru e "Enviado" no WhatsApp.** (`06-detalhe-envios.png`: "5511987654321", "Enviado")
O sistema só abre o WhatsApp; não sabe se a mensagem saiu. Falha de e-mail não tem como tentar de novo.
Sugestão: "+55 (11) 98765-4321"; situação "Aberto no WhatsApp"; botão "Reenviar" em envio com falha. Esforço P.

**M8. Revisões: "Aberta" ambíguo e comparação manual.** (`07-detalhe-revisoes.png`)
"Aberta" na última coluna quer dizer "é esta que você está vendo", mas parece "aberta pelo cliente". O comparativo só
aparece depois de clicar em Comparar. Sugestão: "Você está aqui"; comparar a revisão aberta com a anterior
automaticamente ao abrir a aba. Esforço P.

**M9. Editor de modelo: configuração espremida e sem aviso de alterações não salvas.** (`12-editor-uso-pagina-blocos.png`)
Uso e Página abrem faixas densas acima do editor; "Nenhuma equipe cadastrada" sem caminho para criar; sair sem salvar
perde o que foi feito; a área de edição ocupa a largura toda (não parece uma página A4, então margens e quebras não são
vistas); botões da barra só com ícone, sem dica; "Código fonte" quebra em duas linhas; textos da barra lateral em
10–11 px; não dá para renomear nem reordenar seções.
Sugestão: gaveta lateral "Configurações do modelo" (Uso e Página); aviso ao sair com alterações; editor com largura de
página A4 e as margens do modelo; dicas nos botões; renomear e arrastar seções. Esforço G.

**M10. Modal Enviar: endereços digitados como texto livre.** (`08-modal-enviar-email.png`)
Vários e-mails separados por vírgula num campo de texto, sem validação até enviar. Sugestão: campo de destinatários em
etiquetas (sugere os contatos do cliente e valida cada endereço) e "Ver como o cliente recebe". Esforço M.

## Prioridade baixa

- **B1.** "Fechar" no modal Enviar e "Cancelar" na Nova proposta: usar o mesmo termo. Esforço P.
- **B2.** Ícones dentro de botões entram no nome acessível (leitores de tela e testes leem o caractere do ícone, ex.:
  "󰒊 Enviar"). Marcar os ícones com `aria-hidden`. Esforço P.
- **B3.** Numeração de propostas: dois botões "Salvar" largos e azuis para dois campos. Um botão por bloco, menor, ou um
  só "Salvar". Esforço P.
- **B4.** Destinatário em Condições é um select com aparência diferente dos outros campos. Esforço P.
- **B5.** Pré-visualização do editor: incluir "Baixar PDF de teste" com a proposta escolhida. Esforço P.
- **B6.** Documento salvo e pré-visualização: a altura fixa do quadro corta documentos longos; usar a altura do
  conteúdo. Esforço P.

## O que já está bom
- Aviso da revisão antiga, com o código da atual e "Abrir a revisão atual" (`10-revisao-antiga.png`).
- Avisos do modelo na pré-visualização ("Campo não encontrado") antes de gerar (`05-detalhe-documento.png`).
- Modal Enviar com destinatário, assunto e mensagem já preenchidos e assinatura do vendedor (`08-modal-enviar-email.png`).
- Comparar revisões em linguagem simples ("Quantidade: 10 → 12") (`07-detalhe-revisoes.png`).
- Aceite no celular: campos grandes, assinatura com "Limpar" e botão de confirmação claro (`17-publica-celular-aceite.png`).
- Comprovante de aceite no PDF com dados completos e assinatura.
