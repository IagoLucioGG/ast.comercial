# Lacunas do CRM em relação à Ploomes

Levantamento de 03/12/2026, feito sobre o código da branch `feature/prontidao-erp`
(backend, front e a análise em `mapeamento/analise`). Serve de lista de trabalho.

Tamanho: P = pequeno (até 1 dia), M = médio (alguns dias), G = grande (uma semana ou mais).

## Ordem de trabalho

| # | Item | Tamanho | Situação |
|---|---|---|---|
| 1 | Fechar a brecha do ganho e da perda | P | Feito em `feature/regras-fechamento-negocio` |
| 2 | Responsável no cliente e na pessoa, com restrição de visibilidade | M | Pendente |
| 3 | Histórico de etapas, prazo da etapa e linha do tempo do registro | M | Pendente |
| 4 | Fórmulas e regras de campo executadas no servidor, incluindo obrigatório por etapa | G | Pendente |
| 5 | Motor de bloqueio genérico (regras de negócio da Ploomes) | G | Pendente |
| 6 | Probabilidade por etapa, visões compartilhadas com permissão, etiquetas na prática | P/M | Pendente |
| 7 | Mesclar duplicados, pessoa em várias empresas, lembretes de atividade | M/G | Pendente |
| 8 | Reformular o front com base no protótipo v14 | G | Pendente (pode andar em paralelo) |

## 1. Brecha do ganho e da perda (feito)

Antes:
- Um PATCH com `StatusId` de um status "Ganho" fechava o negócio sem as regras do funil,
  sem aprovação e sem enviar a venda ao ERP.
- `Ganhar` não conferia o estado: dava para ganhar negócio perdido, ou ganhar duas vezes
  e reenviar a venda ao ERP.
- `Ganhar` ignorava o checklist obrigatório da etapa atual.
- Negócio fechado podia mudar de etapa pelo PATCH.

Agora (`Application/Negocios/RegrasFechamentoNegocio.cs`, `NegocioServico`):
- O PATCH recusa (422) mudança de status para outro tipo, mudança de `FechadoEm`, motivo de perda
  em negócio que não está perdido, e troca de etapa ou funil em negócio fechado.
  Trocar entre status do mesmo tipo continua permitido.
- `Ganhar` só aceita negócio aberto e inclui o checklist obrigatório da etapa nas pendências
  (o modal de ganho já mostra essa lista).
- `Perder` só aceita negócio aberto. `Reabrir` só aceita negócio fechado.
- Nova regra opcional do funil: "Exigir motivo da perda" (`Funil.ExigirMotivoAoPerder`,
  migration `AdicionarExigirMotivoAoPerderNoFunil`). Vem desligada.

Ficou de fora: mandar o status anterior no evento `StatusMudou`. O motor de automações ainda não
suporta os filtros "mudou de / mudou para" em nenhum evento, então não teria efeito.

## 2 a 7. Backend

**Contatos**
- `Cliente` e `PessoaContato` não têm responsável. O escopo "Próprios/Equipe" só vale para
  Negócios e Atividades, então um vendedor restrito vê todos os clientes.
- Sem linha do tempo única (atividades e auditoria ficam separadas).
- Sem mesclar duplicados; sem duplicidade para pessoa (e-mail, telefone).
- Pessoa pertence a um único cliente; um telefone e um e-mail por pessoa.
- Etiquetas: só cadastro. Falta aplicar no registro, filtrar e emitir o gatilho `EtiquetaAdicionada`.
- Atividades sem lembrete e sem recorrência.

**Funil**
- `Campo.EtapaFunilId` e `ConfiguracaoCampo.EtapaFunilId` existem, mas nada aplica
  campo obrigatório por etapa.
- `EtapaFunil.DiasParaExpirar` é gravado e não gera alerta nem conta tempo parado.
- Sem histórico de movimentação entre etapas (bloqueia tempo na etapa, conversão por etapa
  e ciclo médio de venda).
- Sem probabilidade por etapa nem valor ponderado.

**Campos, fórmulas e bloqueios**
- Nenhuma fórmula nem `RegraCampo` é avaliada no servidor; tudo depende da tela.
- Campo obrigatório nunca preenchido não é cobrado no servidor.
- `FluxoAprovacao` (alerta, bloqueio, alçada) só dispara em Proposta. Um fluxo para Negócio
  é aceito e nunca roda.
- Não existe regra genérica "não deixa ganhar / avançar / editar se condição".

**Visualizações**
- `VisualizacaoSalva.UsuariosVisiveis` é gravado e ignorado. Qualquer usuário vê, edita e
  apaga a visão de outro.

## 8. Front

- Só 5 componentes base em `src/components/ui`; 14 definições diferentes de botão;
  328 cores escritas direto nos `.vue`; cabeçalho de página diferente em cada tela;
  quase sem adaptação para celular.
- Recomendação: manter o projeto Vue e refazer a camada visual tela a tela, com tokens de
  design e componentes base, usando `ast_comercial_prot_tipo_interativo_v14.html` como referência.
- O protótipo mostra coisas que o backend ainda não tem: notificações, ciclo médio de venda,
  variação dos indicadores contra o período anterior e contadores no menu.

## Outros pontos encontrados

- `npm install` acusa 12 vulnerabilidades no front (2 críticas, 7 altas).
- O projeto de testes mistura `EntityFrameworkCore.Relational` 9.0.1 e 9.0.6 (aviso MSB3277).
- Pendências já listadas no `COMO-CONTINUAR.md` continuam valendo (retry do envio ao ERP,
  chave devolvida pelo ERP, tela de integrações, CI, segredos, `Microsoft.OpenApi`).
