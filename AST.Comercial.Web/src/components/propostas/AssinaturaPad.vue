<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'

/**
 * Área para desenhar a assinatura (mouse, dedo ou caneta). Emite a imagem PNG (data URL) quando há traço,
 * ou null depois de limpar.
 */
const emit = defineEmits<{ 'update:modelValue': [v: string | null] }>()
defineProps<{ modelValue: string | null }>()

const canvas = ref<HTMLCanvasElement | null>(null)
const desenhando = ref(false)
const temTraco = ref(false)
let ultimo: { x: number; y: number } | null = null
let observador: ResizeObserver | null = null

function contexto() {
  const c = canvas.value
  const ctx = c?.getContext('2d')
  if (!c || !ctx) return null
  ctx.lineWidth = 2.2 * (window.devicePixelRatio || 1)
  ctx.lineCap = 'round'
  ctx.lineJoin = 'round'
  ctx.strokeStyle = '#111827'
  return ctx
}

/** Ajusta a resolução ao tamanho na tela (traço nítido); redimensionar apaga, então só no início ou sem traço. */
function ajustar() {
  const c = canvas.value
  if (!c || temTraco.value) return
  const r = window.devicePixelRatio || 1
  c.width = Math.max(1, Math.round(c.clientWidth * r))
  c.height = Math.max(1, Math.round(c.clientHeight * r))
}

function ponto(e: PointerEvent) {
  const c = canvas.value!
  const caixa = c.getBoundingClientRect()
  return { x: ((e.clientX - caixa.left) / caixa.width) * c.width, y: ((e.clientY - caixa.top) / caixa.height) * c.height }
}

function iniciar(e: PointerEvent) {
  e.preventDefault()
  canvas.value?.setPointerCapture(e.pointerId)
  desenhando.value = true
  ultimo = ponto(e)
  const ctx = contexto()
  if (ctx && ultimo) { ctx.beginPath(); ctx.arc(ultimo.x, ultimo.y, ctx.lineWidth / 2, 0, Math.PI * 2); ctx.fillStyle = '#111827'; ctx.fill() }
}

function mover(e: PointerEvent) {
  if (!desenhando.value || !ultimo) return
  e.preventDefault()
  const ctx = contexto()
  const p = ponto(e)
  if (!ctx) return
  ctx.beginPath()
  ctx.moveTo(ultimo.x, ultimo.y)
  ctx.lineTo(p.x, p.y)
  ctx.stroke()
  ultimo = p
  temTraco.value = true
}

function terminar() {
  if (!desenhando.value) return
  desenhando.value = false
  ultimo = null
  if (temTraco.value && canvas.value) emit('update:modelValue', canvas.value.toDataURL('image/png'))
}

function limpar() {
  const c = canvas.value
  c?.getContext('2d')?.clearRect(0, 0, c.width, c.height)
  temTraco.value = false
  ajustar()
  emit('update:modelValue', null)
}

onMounted(() => {
  ajustar()
  if (canvas.value && 'ResizeObserver' in window) { observador = new ResizeObserver(ajustar); observador.observe(canvas.value) }
})
onBeforeUnmount(() => observador?.disconnect())
</script>

<template>
  <div class="assinatura">
    <canvas
      ref="canvas" class="area" role="img" aria-label="Área de assinatura"
      @pointerdown="iniciar" @pointermove="mover" @pointerup="terminar" @pointercancel="terminar" @pointerleave="terminar"
    ></canvas>
    <div class="rodape">
      <span>{{ temTraco ? 'Assinatura desenhada.' : 'Assine com o mouse ou o dedo.' }}</span>
      <button type="button" class="limpar" :disabled="!temTraco" @click="limpar">Limpar</button>
    </div>
  </div>
</template>

<style scoped>
.assinatura { display: flex; flex-direction: column; gap: 6px; }
.area { width: 100%; height: 150px; background: #fff; border: 1px dashed #9ca3af; border-radius: 8px; touch-action: none; cursor: crosshair; }
.rodape { display: flex; justify-content: space-between; align-items: center; font-size: 12px; color: #6b7280; }
.limpar { background: none; border: 1px solid #d1d5db; border-radius: 6px; padding: 4px 10px; font-size: 12px; cursor: pointer; color: inherit; }
.limpar:disabled { opacity: .5; cursor: default; }
</style>
