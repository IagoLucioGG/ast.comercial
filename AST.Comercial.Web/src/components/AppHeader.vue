<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { useFunisStore } from '@/stores/funis'
import { textosFunil } from '@/composables/textosFunil'
import { useTemaStore } from '@/stores/tema'
import { useAtalhos, ATALHOS } from '@/composables/useAtalhos'
import { useAst } from '@/composables/useAst'
import { usePermissoes } from '@/composables/usePermissoes'
import BuscaGlobal from '@/components/busca/BuscaGlobal.vue'
import UiModal from '@/components/ui/UiModal.vue'
import emblema from '@/assets/emblema.png'
import { useMarca } from '@/composables/useMarca'

defineEmits<{ 'toggle-sidebar': [] }>()

const router = useRouter()
const auth = useAuthStore()
const tema = useTemaStore()
const ast = useAst()
const { nomeSistema, personalizado: marcaPersonalizada, logoUrl: logoMarca } = useMarca()
const { pode, perfil, perfilNome, administrador } = usePermissoes()
// Só decide depois de o status chegar; antes disso a barra normal continua visível.
const astNaoConfigurado = computed(() => ast.status.value !== null && !ast.disponivel.value)
const menuAberto = ref(false)
const criarAberto = ref(false)
const ajudaAberta = ref(false)
const busca = ref<InstanceType<typeof BuscaGlobal> | null>(null)
const criarRaiz = ref<HTMLElement | null>(null)
const usuarioRaiz = ref<HTMLElement | null>(null)

// Convenção: a lista de cada entidade abre o formulário de criação com ?novo=1.
const CRIACAO = [
  { rotulo: 'Novo negócio', icone: 'mdi-handshake-outline', rota: '/negocios', entidade: 'Negocio' },
  { rotulo: 'Novo cliente', icone: 'mdi-domain', rota: '/clientes', entidade: 'Cliente' },
  { rotulo: 'Novo contato', icone: 'mdi-account-plus-outline', rota: '/contatos', entidade: 'PessoaContato' },
  { rotulo: 'Nova atividade', icone: 'mdi-calendar-check-outline', rota: '/atividades', entidade: 'Atividade' },
  { rotulo: 'Nova proposta', icone: 'mdi-file-document-outline', rota: '/propostas', entidade: 'Proposta' },
]
// Na tela de negócios, "Novo negócio" usa o nome do funil escolhido ("Nova oportunidade").
const route = useRoute()
const funis = useFunisStore()
const rotuloNegocio = computed(() =>
  route.path === '/negocios' ? textosFunil(funis.funilPorId(funis.funilSelecionadoId)).novo : 'Novo negócio')
const criacao = computed(() => CRIACAO.filter((c) => pode(c.entidade, 'criar'))
  .map((c) => (c.entidade === 'Negocio' ? { ...c, rotulo: rotuloNegocio.value } : c)))

const atrasadas = computed(() => ast.briefing.value?.contagens.atividadesAtrasadas ?? 0)
// Nome do perfil de acesso; sem ele (permissões ainda carregando), o rótulo do tipo base.
const perfilTexto = computed(() => perfilNome.value
  ? perfilNome.value
  : ({ Administrador: 'Administrador', Gerente: 'Gestor comercial', Vendedor: 'Comercial', Visualizador: 'Visualizador' } as Record<string, string>)[perfil.value] ?? 'Comercial')

function criar(rota: string) {
  criarAberto.value = false
  router.push({ path: rota, query: { novo: '1' } })
}

useAtalhos({
  buscar: () => busca.value?.focar(),
  navegar: (caminho) => router.push(caminho),
  ajuda: () => { ajudaAberta.value = true },
})

function fecharAoClicarFora(e: MouseEvent) {
  const alvo = e.target as Node
  if (criarAberto.value && !criarRaiz.value?.contains(alvo)) criarAberto.value = false
  if (menuAberto.value && !usuarioRaiz.value?.contains(alvo)) menuAberto.value = false
}
function fecharComEsc(e: KeyboardEvent) {
  if (e.key === 'Escape') { criarAberto.value = false; menuAberto.value = false }
}
onMounted(() => {
  document.addEventListener('mousedown', fecharAoClicarFora)
  document.addEventListener('keydown', fecharComEsc)
  ast.carregarStatus()
})
onBeforeUnmount(() => {
  document.removeEventListener('mousedown', fecharAoClicarFora)
  document.removeEventListener('keydown', fecharComEsc)
})
</script>

<template>
  <header class="hd">
    <div class="hd-esq">
      <button class="hd-ic" type="button" aria-label="Abrir ou recolher o menu" @click="$emit('toggle-sidebar')">
        <i class="mdi mdi-menu" aria-hidden="true"></i>
      </button>
      <router-link to="/" class="hd-marca" :aria-label="`${nomeSistema}, ir para o Resumo`">
        <img :src="logoMarca ?? emblema" alt="" class="hd-emblema" :class="{ 'hd-logo': !!logoMarca }" />
        <span v-if="!marcaPersonalizada" class="hd-nome"><strong>AST</strong><small>COMERCIAL</small></span>
        <span v-else class="hd-nome"><strong>{{ nomeSistema }}</strong></span>
      </router-link>
    </div>

    <div class="hd-centro">
      <div v-if="astNaoConfigurado" class="hd-ast-off" :title="administrador ? undefined : 'Peça ao administrador para ligar o Ast.'">
        <i class="mdi mdi-creation" aria-hidden="true"></i>
        <input type="text" disabled placeholder="Ast não configurado" aria-label="Ast não configurado" />
        <router-link v-if="administrador" class="hd-ast-cfg" :to="{ name: 'admin-painel', params: { painel: 'ast' } }">Configurar</router-link>
      </div>
      <BuscaGlobal v-else ref="busca" :modo-ast="ast.moduloAtivo.value" :placeholder="ast.moduloAtivo.value ? 'Pergunte ao Ast… ex.: quais propostas vencem essa semana?' : 'Buscar… ( / )'" @perguntar="ast.perguntar" />
    </div>

    <div class="hd-dir">
      <div v-if="criacao.length" ref="criarRaiz" class="hd-criar">
        <button class="hd-novo" type="button" @click="criar(criacao[0]!.rota)">
          <i class="mdi mdi-plus" aria-hidden="true"></i><span class="hd-novo-txt">{{ criacao[0]!.rotulo }}</span>
        </button>
        <button v-if="criacao.length > 1" class="hd-novo hd-novo-mais" type="button" aria-label="Mais opções de criação" aria-haspopup="menu" :aria-expanded="criarAberto" @click="criarAberto = !criarAberto">
          <i class="mdi mdi-chevron-down" aria-hidden="true"></i>
        </button>
        <div v-if="criarAberto" class="hd-drop" role="menu">
          <button v-for="c in criacao" :key="c.rota" class="hd-item" type="button" role="menuitem" @click="criar(c.rota)">
            <i class="mdi" :class="c.icone" aria-hidden="true"></i> {{ c.rotulo }}
          </button>
        </div>
      </div>

      <router-link v-if="pode('Atividade', 'ver')" to="/atividades" class="hd-ic hd-sino" :title="atrasadas ? `${atrasadas} atividade(s) atrasada(s)` : 'Atividades'" :aria-label="atrasadas ? `${atrasadas} atividades atrasadas` : 'Atividades'">
        <i class="mdi mdi-bell-outline" aria-hidden="true"></i>
        <span v-if="atrasadas" class="hd-ponto" aria-hidden="true"></span>
      </router-link>

      <div ref="usuarioRaiz" class="hd-usuario">
        <button class="hd-usuario-btn" type="button" aria-haspopup="menu" :aria-expanded="menuAberto" @click="menuAberto = !menuAberto">
          <span class="av-iniciais hd-av">{{ auth.iniciais }}</span>
          <span class="hd-usuario-txt"><strong>{{ auth.nome }}</strong><small>{{ perfilTexto }}</small></span>
        </button>
        <div v-if="menuAberto" class="hd-drop hd-drop-dir" role="menu">
          <button class="hd-item" type="button" role="menuitem" @click="tema.alternar(); menuAberto = false">
            <i class="mdi" :class="tema.dark ? 'mdi-weather-sunny' : 'mdi-weather-night'" aria-hidden="true"></i>
            {{ tema.dark ? 'Tema claro' : 'Tema escuro' }}
          </button>
          <button class="hd-item" type="button" role="menuitem" @click="router.push({ name: 'minha-conta' }); menuAberto = false">
            <i class="mdi mdi-account-lock-outline" aria-hidden="true"></i> Minha conta
          </button>
          <button class="hd-item" type="button" role="menuitem" @click="ajudaAberta = true; menuAberto = false">
            <i class="mdi mdi-keyboard-outline" aria-hidden="true"></i> Atalhos de teclado
          </button>
          <hr />
          <button class="hd-item hd-sair" type="button" role="menuitem" @click="auth.logout()">
            <i class="mdi mdi-logout" aria-hidden="true"></i> Sair
          </button>
        </div>
      </div>
    </div>

    <UiModal v-model="ajudaAberta" titulo="Atalhos de teclado" largura="420px">
      <ul class="atalhos-lista">
        <li v-for="a in ATALHOS" :key="a.descricao">
          <span>{{ a.descricao }}</span>
          <span class="teclas">
            <template v-for="(t, i) in a.teclas" :key="t">
              <span v-if="i > 0">depois</span>
              <kbd>{{ t }}</kbd>
            </template>
          </span>
        </li>
      </ul>
    </UiModal>
  </header>
</template>

<style scoped>
.hd { position: sticky; top: 0; z-index: 50; height: var(--header-h); display: flex; align-items: center; gap: 16px; padding: 0 16px; background: var(--bg-surface); border-bottom: 1px solid var(--border); }
.hd-esq { display: flex; align-items: center; gap: 10px; flex-shrink: 0; width: 212px; }
.hd-centro { flex: 1; min-width: 0; display: flex; justify-content: center; }
.hd-ast-off { display: flex; align-items: center; gap: 8px; width: 100%; max-width: 560px; padding: 4px 4px 4px 14px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg-primary); }
.hd-ast-off .mdi { color: var(--text-muted); font-size: 18px; }
.hd-ast-off input { flex: 1; min-width: 0; border: 0; background: transparent; font-size: 13px; cursor: not-allowed; }
.hd-ast-off input::placeholder { color: var(--text-muted); }
.hd-ast-cfg { flex-shrink: 0; height: 32px; padding: 0 16px; display: inline-flex; align-items: center; border-radius: 8px; background: var(--accent); color: var(--accent-contrast); font-size: 13px; font-weight: 600; text-decoration: none; }
.hd-ast-cfg:hover { background: var(--accent-hover); }
.hd-dir { display: flex; align-items: center; gap: 10px; flex-shrink: 0; }
.hd-ic { position: relative; width: 36px; height: 36px; border: 1px solid var(--border); border-radius: 9px; background: var(--bg-surface); color: var(--text-secondary); display: inline-flex; align-items: center; justify-content: center; cursor: pointer; text-decoration: none; }
.hd-ic:hover { color: var(--text-primary); border-color: var(--border-forte); }
.hd-ic .mdi { font-size: 20px; }
.hd-marca { display: flex; align-items: center; gap: 8px; text-decoration: none; color: var(--text-primary); }
.hd-emblema { width: 30px; height: 30px; object-fit: contain; }
.hd-emblema.hd-logo { width: auto; max-width: 150px; }
.hd-nome { display: flex; flex-direction: column; line-height: 1; }
.hd-nome strong { font-size: 16px; font-weight: 800; letter-spacing: .12em; }
.hd-nome small { font-size: 9px; font-weight: 600; letter-spacing: .22em; color: var(--text-muted); margin-top: 3px; }
.hd-criar { position: relative; display: flex; }
.hd-novo { height: 36px; display: inline-flex; align-items: center; gap: 4px; padding: 0 14px; border: 0; background: var(--accent); color: var(--accent-contrast); font-size: 13px; font-weight: 600; cursor: pointer; border-radius: 9px; }
.hd-novo:hover { background: var(--accent-hover); }
.hd-novo .mdi { font-size: 18px; }
.hd-criar .hd-novo:first-child:not(:last-of-type) { border-radius: 9px 0 0 9px; }
.hd-novo-mais { padding: 0 8px; border-radius: 0 9px 9px 0; border-left: 1px solid rgba(255, 255, 255, .25); }
.hd-sino .hd-ponto { position: absolute; top: 7px; right: 8px; width: 8px; height: 8px; border-radius: 50%; background: var(--danger); box-shadow: 0 0 0 2px var(--bg-surface); }
.hd-usuario { position: relative; }
.hd-usuario-btn { display: flex; align-items: center; gap: 8px; padding: 3px 6px; border: 0; border-radius: 9px; background: none; cursor: pointer; text-align: left; color: var(--text-primary); }
.hd-usuario-btn:hover { background: var(--bg-elevated); }
.hd-av { width: 34px; height: 34px; font-size: 12px; background: var(--sidebar-bg); color: #fff; }
.hd-usuario-txt { display: flex; flex-direction: column; line-height: 1.2; }
.hd-usuario-txt strong { font-size: 13px; font-weight: 600; white-space: nowrap; }
.hd-usuario-txt small { font-size: 11px; color: var(--text-muted); }
.hd-drop { position: absolute; top: calc(100% + 6px); left: 0; min-width: 200px; padding: 6px; background: var(--bg-surface); border: 1px solid var(--border); border-radius: var(--raio); box-shadow: var(--sombra-flutuante); z-index: 100; }
.hd-drop-dir { left: auto; right: 0; }
.hd-drop hr { border: 0; border-top: 1px solid var(--border); margin: 4px 0; }
.hd-item { width: 100%; display: flex; align-items: center; gap: 8px; padding: 8px 10px; border: 0; border-radius: var(--raio-sm); background: none; color: var(--text-secondary); font-size: 13px; cursor: pointer; text-align: left; }
.hd-item:hover { background: var(--bg-elevated); color: var(--text-primary); }
.hd-item .mdi { font-size: 17px; }
.hd-sair:hover { background: var(--danger-soft); color: var(--danger); }
.atalhos-lista { list-style: none; display: flex; flex-direction: column; gap: 10px; }
.atalhos-lista li { display: flex; justify-content: space-between; align-items: center; font-size: 13px; color: var(--text-secondary); }
.teclas { display: inline-flex; gap: 4px; align-items: center; }
.teclas span { color: var(--text-muted); font-size: 11px; }
kbd { min-width: 22px; padding: 2px 7px; text-align: center; border-radius: 5px; font-size: 12px; background: var(--bg-elevated); border: 1px solid var(--border); color: var(--text-primary); font-family: inherit; }

@media (max-width: 1100px) {
  .hd-esq { width: auto; }
  .hd-usuario-txt { display: none; }
}
@media (max-width: 760px) {
  .hd { gap: 8px; padding: 0 10px; }
  .hd-nome { display: none; }
  .hd-novo-txt { display: none; }
  .hd-novo { padding: 0 10px; }
  .hd-centro :deep(.btn-perguntar) { display: none; }
}
@media (max-width: 520px) {
  .hd-marca, .hd-sino { display: none; }
}
</style>
