<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { apiEnviarArquivo, apiRequest } from '@/services/api'
import { useToast } from '@/composables/useToast'
import { aplicarMarca } from '@/composables/useMarca'
import { NOME_PADRAO, avisosDeCores, clarear, contraste, corTexto, escurecer, normalizarCor, variaveisDaMarca, type MarcaConta } from '@/composables/marca'
import { msgErro } from './comum/adminApi'
import './comum/admin-comum.css'

const TAMANHO_LOGO = 512 * 1024
const TAMANHO_FAVICON = 128 * 1024
const toast = useToast()
const carregando = ref(false)
const erro = ref('')
const salvando = ref(false)
const enviando = ref<'logo' | 'favicon' | ''>('')
const marca = ref<MarcaConta | null>(null)
const nome = ref('')
const principal = ref('')
const destaque = ref('')
const avisosServidor = ref<string[]>([])

function paraForm(m: MarcaConta) {
  marca.value = m
  nome.value = m.nomeSistemaPersonalizado ?? ''
  principal.value = m.corPrincipal ?? ''
  destaque.value = m.corDestaque ?? ''
  avisosServidor.value = m.avisos ?? []
}

async function carregar() {
  carregando.value = true
  erro.value = ''
  try {
    paraForm(await apiRequest<MarcaConta>('GET', '/api/aparencia'))
  } catch (e) {
    erro.value = msgErro(e, 'Não foi possível carregar a aparência.')
  } finally {
    carregando.value = false
  }
}
onMounted(carregar)

const principalOk = computed(() => !principal.value.trim() || !!normalizarCor(principal.value))
const destaqueOk = computed(() => !destaque.value.trim() || !!normalizarCor(destaque.value))
const principalHex = computed(() => normalizarCor(principal.value))
const destaqueHex = computed(() => normalizarCor(destaque.value))
const avisos = computed(() => avisosDeCores(principal.value, destaque.value))
const variacoes = computed(() => {
  const v: { nome: string; cor: string }[] = []
  const d = destaqueHex.value
  if (d) v.push({ nome: 'Destaque', cor: d }, { nome: 'Destaque ao passar o mouse', cor: escurecer(d, 0.12) }, { nome: 'Destaque suave (fundos)', cor: clarear(d, 0.9) })
  const p = principalHex.value
  if (p) v.push({ nome: 'Principal', cor: p }, { nome: 'Principal clara', cor: clarear(p, 0.5) }, { nome: 'Principal suave', cor: clarear(p, 0.9) })
  return v
})
const previaEstilo = computed(() => variaveisDaMarca(principal.value, destaque.value))
const razaoDestaque = computed(() => (destaqueHex.value ? contraste(destaqueHex.value, '#ffffff').toFixed(1).replace('.', ',') : null))

const original = computed(() => ({ n: marca.value?.nomeSistemaPersonalizado ?? '', p: marca.value?.corPrincipal ?? '', d: marca.value?.corDestaque ?? '' }))
const sujo = computed(() => nome.value.trim() !== original.value.n || (principalHex.value ?? principal.value.trim()) !== original.value.p || (destaqueHex.value ?? destaque.value.trim()) !== original.value.d)

function escolherCor(alvo: 'principal' | 'destaque', e: Event) {
  const v = (e.target as HTMLInputElement).value
  if (alvo === 'principal') principal.value = v
  else destaque.value = v
}

async function salvar() {
  if (salvando.value || !sujo.value || !principalOk.value || !destaqueOk.value) return
  salvando.value = true
  try {
    const m = await apiRequest<MarcaConta>('PUT', '/api/aparencia', { nomeSistema: nome.value.trim(), corPrincipal: principal.value.trim(), corDestaque: destaque.value.trim() })
    paraForm(m)
    aplicarMarca(m)
    toast.success('Aparência salva.')
  } catch (e) {
    toast.error(msgErro(e))
  } finally {
    salvando.value = false
  }
}

function descartar() { if (marca.value) paraForm(marca.value) }

async function enviar(tipo: 'logo' | 'favicon', e: Event) {
  const entrada = e.target as HTMLInputElement
  const arquivo = entrada.files?.[0]
  entrada.value = ''
  if (!arquivo) return
  const limite = tipo === 'logo' ? TAMANHO_LOGO : TAMANHO_FAVICON
  if (arquivo.size > limite) { toast.error(`${tipo === 'logo' ? 'A logo' : 'O favicon'} pode ter até ${limite / 1024} KB.`); return }
  enviando.value = tipo
  try {
    const m = await apiEnviarArquivo<MarcaConta>(`/api/aparencia/${tipo}`, arquivo)
    marca.value = m
    aplicarMarca(m)
    toast.success(tipo === 'logo' ? 'Logo atualizada.' : 'Favicon atualizado.')
  } catch (err) {
    toast.error(msgErro(err))
  } finally {
    enviando.value = ''
  }
}

async function remover(tipo: 'logo' | 'favicon') {
  enviando.value = tipo
  try {
    const m = await apiRequest<MarcaConta>('DELETE', `/api/aparencia/${tipo}`)
    marca.value = m
    aplicarMarca(m)
    toast.success(tipo === 'logo' ? 'Logo removida.' : 'Favicon removido.')
  } catch (err) {
    toast.error(msgErro(err))
  } finally {
    enviando.value = ''
  }
}
</script>

<template>
  <div class="adm-tela">
    <div v-if="carregando" class="adm-vazio">Carregando...</div>
    <div v-else-if="erro" class="adm-erro">{{ erro }}<br /><button class="adm-btn" @click="carregar">Tentar novamente</button></div>
    <form v-else class="ap-form" @submit.prevent="salvar">
      <fieldset class="ap-bloco">
        <legend>Nome e imagens</legend>
        <div class="adm-campo">
          <label for="ap-nome">Nome exibido do sistema</label>
          <input id="ap-nome" v-model="nome" class="adm-input" type="text" maxlength="60" :placeholder="NOME_PADRAO" />
          <small class="ap-ajuda">Aparece no menu, na aba do navegador e nos e-mails. Vazio: "{{ NOME_PADRAO }}".</small>
        </div>
        <div class="ap-imagens">
          <div class="ap-imagem">
            <span class="ap-rotulo">Logo</span>
            <div class="ap-previa"><img v-if="marca?.logoUrl" :src="marca.logoUrl" alt="Logo da empresa" /><span v-else class="ap-sem">Sem logo</span></div>
            <div class="ap-acoes">
              <label class="adm-btn" :class="{ desabilitado: !!enviando }">
                {{ enviando === 'logo' ? 'Enviando...' : marca?.logoUrl ? 'Trocar' : 'Enviar' }}
                <input class="ap-arquivo" type="file" accept=".png,.jpg,.jpeg,.svg,image/png,image/jpeg,image/svg+xml" :disabled="!!enviando" aria-label="Enviar logo" @change="enviar('logo', $event)" />
              </label>
              <button v-if="marca?.logoUrl" type="button" class="adm-btn" :disabled="!!enviando" @click="remover('logo')">Remover</button>
            </div>
            <small class="ap-ajuda">PNG, JPG ou SVG, até 512 KB. SVG com script é recusado.</small>
          </div>
          <div class="ap-imagem">
            <span class="ap-rotulo">Favicon</span>
            <div class="ap-previa ap-pequena"><img v-if="marca?.faviconUrl" :src="marca.faviconUrl" alt="Favicon" /><span v-else class="ap-sem">Padrão</span></div>
            <div class="ap-acoes">
              <label class="adm-btn" :class="{ desabilitado: !!enviando }">
                {{ enviando === 'favicon' ? 'Enviando...' : marca?.faviconUrl ? 'Trocar' : 'Enviar' }}
                <input class="ap-arquivo" type="file" accept=".png,.jpg,.jpeg,.svg,.ico,image/png,image/jpeg,image/svg+xml,image/x-icon" :disabled="!!enviando" aria-label="Enviar favicon" @change="enviar('favicon', $event)" />
              </label>
              <button v-if="marca?.faviconUrl" type="button" class="adm-btn" :disabled="!!enviando" @click="remover('favicon')">Remover</button>
            </div>
            <small class="ap-ajuda">PNG, JPG, SVG ou ICO, até 128 KB.</small>
          </div>
        </div>
      </fieldset>

      <fieldset class="ap-bloco">
        <legend>Cores</legend>
        <div class="ap-cores">
          <div class="adm-campo">
            <label for="ap-principal">Cor principal</label>
            <div class="ap-cor">
              <input type="color" :value="principalHex ?? '#13214a'" aria-label="Escolher a cor principal" @input="escolherCor('principal', $event)" />
              <input id="ap-principal" v-model="principal" class="adm-input" type="text" maxlength="7" placeholder="#13214A" :aria-invalid="!principalOk" />
            </div>
            <small class="ap-ajuda">Menu lateral e cabeçalho dos e-mails.</small>
            <span v-if="!principalOk" class="adm-invalido" role="alert">Use o formato #RRGGBB.</span>
          </div>
          <div class="adm-campo">
            <label for="ap-destaque">Cor de destaque</label>
            <div class="ap-cor">
              <input type="color" :value="destaqueHex ?? '#1f4fd8'" aria-label="Escolher a cor de destaque" @input="escolherCor('destaque', $event)" />
              <input id="ap-destaque" v-model="destaque" class="adm-input" type="text" maxlength="7" placeholder="#1F4FD8" :aria-invalid="!destaqueOk" />
            </div>
            <small class="ap-ajuda">Botões, links e item ativo do menu.<template v-if="razaoDestaque"> Contraste com o branco: {{ razaoDestaque }}:1.</template></small>
            <span v-if="!destaqueOk" class="adm-invalido" role="alert">Use o formato #RRGGBB.</span>
          </div>
        </div>
        <ul v-if="avisos.length || avisosServidor.length" class="ap-avisos" role="status">
          <li v-for="a in (avisos.length ? avisos : avisosServidor)" :key="a"><i class="mdi mdi-alert-outline" aria-hidden="true"></i> {{ a }}</li>
        </ul>
        <div v-if="variacoes.length" class="ap-variacoes" aria-label="Variações geradas">
          <span v-for="v in variacoes" :key="v.nome" class="ap-amostra" :title="`${v.nome}: ${v.cor}`">
            <i :style="{ background: v.cor, color: corTexto(v.cor) }">Aa</i>{{ v.nome }}
          </span>
        </div>
        <div v-if="principalHex || destaqueHex" class="ap-exemplo" :style="previaEstilo" aria-hidden="true">
          <div class="ap-menu"><span class="ap-item ativo">Negócios</span><span class="ap-item">Clientes</span></div>
          <div class="ap-tela"><span class="ap-botao">Salvar</span><span class="ap-link">Ver detalhes</span></div>
        </div>
      </fieldset>

      <p class="ap-nota">
        A tela de login continua padrão: o sistema só sabe qual é a empresa depois que a pessoa entra. A marca vale para o menu,
        as páginas públicas (proposta e formulários externos) e os e-mails enviados.
      </p>
      <div class="ap-botoes">
        <button type="button" class="adm-btn" :disabled="!sujo || salvando" @click="descartar">Descartar alterações</button>
        <button type="submit" class="adm-btn primario" :disabled="!sujo || salvando || !principalOk || !destaqueOk">{{ salvando ? 'Salvando...' : 'Salvar' }}</button>
      </div>
    </form>
  </div>
</template>

<style scoped>
.ap-form { max-width: 720px; display: flex; flex-direction: column; gap: 18px; }
.ap-bloco { border: 1px solid var(--border); border-radius: 10px; padding: 14px 16px; display: flex; flex-direction: column; gap: 14px; }
.ap-bloco legend { padding: 0 6px; font-size: 12px; color: var(--text-muted); }
.ap-ajuda { font-size: 12px; color: var(--text-muted); line-height: 1.4; }
.ap-imagens, .ap-cores { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 16px; }
.ap-imagem { display: flex; flex-direction: column; gap: 8px; }
.ap-rotulo { font-size: 13px; font-weight: 600; color: var(--text-primary); }
.ap-previa { height: 72px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg-surface); display: flex; align-items: center; justify-content: center; overflow: hidden; }
.ap-previa img { max-width: 100%; max-height: 100%; object-fit: contain; }
.ap-previa.ap-pequena { width: 72px; }
.ap-sem { font-size: 12px; color: var(--text-muted); }
.ap-acoes { display: flex; gap: 8px; }
.ap-acoes label { position: relative; overflow: hidden; }
.ap-acoes label.desabilitado { opacity: .5; pointer-events: none; }
.ap-arquivo { position: absolute; inset: 0; opacity: 0; cursor: pointer; font-size: 0; }
.ap-cor { display: flex; gap: 8px; align-items: center; }
.ap-cor input[type='color'] { width: 40px; height: 36px; padding: 0; border: 1px solid var(--border); border-radius: 8px; background: var(--bg-surface); cursor: pointer; }
.ap-avisos { margin: 0; padding: 10px 12px; list-style: none; border-radius: 8px; background: var(--warn-soft); color: var(--warn); font-size: 13px; display: flex; flex-direction: column; gap: 6px; }
.ap-variacoes { display: flex; flex-wrap: wrap; gap: 10px; }
.ap-amostra { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; color: var(--text-secondary); }
.ap-amostra i { display: inline-flex; width: 30px; height: 24px; align-items: center; justify-content: center; border-radius: 6px; border: 1px solid var(--border); font-style: normal; font-size: 11px; font-weight: 700; }
.ap-exemplo { display: flex; border: 1px solid var(--border); border-radius: 10px; overflow: hidden; height: 96px; }
.ap-menu { width: 130px; padding: 10px; display: flex; flex-direction: column; gap: 6px; background: var(--sidebar-bg, #13214a); }
.ap-item { padding: 5px 8px; border-radius: 6px; font-size: 12px; color: var(--sidebar-text, #c7d0e6); }
.ap-item.ativo { background: var(--sidebar-ativo, #1f4fd8); color: var(--accent-contrast, #fff); }
.ap-tela { flex: 1; padding: 14px; display: flex; flex-direction: column; align-items: flex-start; gap: 10px; background: var(--bg-surface); }
.ap-botao { padding: 6px 14px; border-radius: 8px; font-size: 12px; font-weight: 600; background: var(--accent, #1f4fd8); color: var(--accent-contrast, #fff); }
.ap-link { font-size: 12px; color: var(--accent, #1f4fd8); text-decoration: underline; }
.ap-nota { margin: 0; font-size: 12px; color: var(--text-muted); line-height: 1.5; }
.ap-botoes { display: flex; justify-content: flex-end; gap: 8px; }
</style>
