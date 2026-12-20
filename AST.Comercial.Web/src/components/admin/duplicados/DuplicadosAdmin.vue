<script setup lang="ts">
// Gestão de dados > Duplicados: grupos de possíveis duplicados de clientes e contatos, com "Mesclar" em cada grupo.
// O servidor agrupa e pagina no banco; aqui só se mostra a página pedida.
import { computed, onMounted, ref, watch } from 'vue'
import UiTabs, { type AbaConfig } from '@/components/ui/UiTabs.vue'
import MesclarRegistrosModal from '@/components/mesclagem/MesclarRegistrosModal.vue'
import { usePermissoes } from '@/composables/usePermissoes'
import { mensagemErro } from '@/composables/useEntidadeDetalhe'
import { CRITERIOS, ENTIDADE_PERMISSAO, listarDuplicados, type PaginaDuplicados } from '@/components/mesclagem/mesclagemApi'

const TAMANHO = 20
const { pode } = usePermissoes()

const tipos: { tipo: 'clientes' | 'contatos'; rotulo: string }[] = [
  { tipo: 'clientes', rotulo: 'Clientes' },
  { tipo: 'contatos', rotulo: 'Contatos' },
]
const disponiveis = computed(() => tipos.filter((t) => pode(ENTIDADE_PERMISSAO[t.tipo], 'mesclar')))
const tipo = ref<'clientes' | 'contatos'>('clientes')
const criterio = ref(CRITERIOS.clientes[0]!.chave)
const pagina = ref(1)
const dados = ref<PaginaDuplicados | null>(null)
const carregando = ref(false)
const erro = ref('')

const abasTipo = computed<AbaConfig[]>(() => disponiveis.value.map((t) => ({ chave: t.tipo, rotulo: t.rotulo })))
const abasCriterio = computed<AbaConfig[]>(() => CRITERIOS[tipo.value].map((c) => ({ chave: c.chave, rotulo: c.rotulo })))
const totalPaginas = computed(() => Math.max(1, Math.ceil((dados.value?.total ?? 0) / TAMANHO)))

// O primeiro registro do grupo fica; "Mesclar" em outro registro do grupo junta os dois (a tela deixa trocar qual fica).
const mesclando = ref<{ fica: number; sai: number } | null>(null)
const modalAberto = ref(false)

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    dados.value = await listarDuplicados(tipo.value, criterio.value, pagina.value, TAMANHO)
  } catch (e) {
    dados.value = null
    erro.value = mensagemErro(e, 'Não foi possível buscar os duplicados')
  } finally {
    carregando.value = false
  }
}

watch(tipo, (t) => { criterio.value = CRITERIOS[t][0]!.chave })
watch(criterio, () => { if (pagina.value !== 1) pagina.value = 1; else void carregar() })
watch(pagina, () => void carregar())

function abrirMesclagem(fica: number, sai: number) {
  mesclando.value = { fica, sai }
  modalAberto.value = true
}

onMounted(() => {
  if (disponiveis.value.length && !disponiveis.value.some((t) => t.tipo === tipo.value)) tipo.value = disponiveis.value[0]!.tipo
  else void carregar()
})
</script>

<template>
  <div class="du">
    <p class="du-intro">
      Possíveis duplicados de clientes e contatos. Confira cada grupo e use "Mesclar" para juntar os registros: os vínculos
      (contatos, negócios, atividades, propostas, etiquetas) passam para o registro que fica.
    </p>

    <p v-if="!disponiveis.length" class="du-vazio" role="status">Seu perfil não pode mesclar clientes nem contatos.</p>
    <template v-else>
      <UiTabs v-if="disponiveis.length > 1" v-model="tipo" :abas="abasTipo" />
      <UiTabs v-model="criterio" :abas="abasCriterio" />

      <p v-if="erro" class="du-erro" role="alert">{{ erro }}</p>
      <p v-else-if="carregando" class="du-vazio" role="status">Procurando duplicados...</p>
      <p v-else-if="!dados?.grupos.length" class="du-vazio" role="status">Nenhum grupo de duplicados com este critério.</p>
      <template v-else>
        <p class="du-total" role="status">{{ dados.total }} {{ dados.total === 1 ? 'grupo' : 'grupos' }}</p>
        <ul class="du-grupos">
          <li v-for="g in dados.grupos" :key="g.chave + g.registros[0]?.id" class="du-grupo">
            <header class="du-cab"><i class="mdi mdi-content-copy" aria-hidden="true"></i> <span>{{ g.chave }}</span></header>
            <ul class="du-regs">
              <li v-for="(r, i) in g.registros" :key="r.id">
                <span class="du-reg">
                  <strong>{{ r.titulo }}</strong>
                  <small>#{{ r.id }}<template v-if="r.detalhe"> · {{ r.detalhe }}</template></small>
                </span>
                <button v-if="i > 0" type="button" class="du-btn" @click="abrirMesclagem(g.registros[0]!.id, r.id)">
                  <i class="mdi mdi-call-merge" aria-hidden="true"></i> Mesclar
                </button>
              </li>
            </ul>
          </li>
        </ul>
        <nav v-if="totalPaginas > 1" class="du-pag" aria-label="Páginas">
          <button type="button" class="du-btn" :disabled="pagina <= 1" @click="pagina--">Anterior</button>
          <span>Página {{ pagina }} de {{ totalPaginas }}</span>
          <button type="button" class="du-btn" :disabled="pagina >= totalPaginas" @click="pagina++">Próxima</button>
        </nav>
      </template>
    </template>

    <MesclarRegistrosModal
      v-if="mesclando" v-model="modalAberto" :tipo="tipo" :registro-id="mesclando.fica" :outro-id="mesclando.sai"
      @mesclado="carregar"
    />
  </div>
</template>

<style scoped>
.du { display: flex; flex-direction: column; gap: 14px; }
.du-intro { margin: 0; max-width: 720px; font-size: 13px; line-height: 1.5; color: var(--text-muted); }
.du-vazio, .du-total { margin: 0; font-size: 13px; color: var(--text-secondary); }
.du-erro { margin: 0; padding: 8px 12px; border-radius: 8px; font-size: 13px; color: #ff6b6b; background: rgba(255, 107, 107, .1); }
.du-grupos { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 10px; }
.du-grupo { border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); overflow: hidden; }
.du-cab { display: flex; align-items: center; gap: 8px; padding: 8px 14px; font-size: 12px; font-weight: 600; color: var(--text-secondary); background: var(--bg-secondary); border-bottom: 1px solid var(--border); }
.du-cab .mdi { color: var(--accent); }
.du-regs { list-style: none; margin: 0; padding: 8px 14px; display: flex; flex-direction: column; gap: 8px; }
.du-regs li { display: flex; align-items: center; justify-content: space-between; gap: 12px; font-size: 13px; color: var(--text-primary); }
.du-reg { display: flex; flex-direction: column; min-width: 0; }
.du-regs small { font-size: 12px; color: var(--text-muted); }
.du-pag { display: flex; align-items: center; justify-content: center; gap: 12px; font-size: 12px; color: var(--text-secondary); }
.du-btn { display: inline-flex; align-items: center; gap: 6px; padding: 7px 14px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg-elevated); color: var(--text-primary); font-size: 12px; font-weight: 600; cursor: pointer; font-family: inherit; }
.du-btn:hover:not(:disabled) { border-color: var(--accent); }
.du-btn:disabled { opacity: .5; cursor: default; }
</style>
