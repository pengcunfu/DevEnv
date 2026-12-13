<script setup lang="ts">
import { computed } from 'vue'

const props = withDefaults(defineProps<{
  values: number[]
  max: number
  color?: string
  height?: number
}>(), {
  color: 'var(--accent)',
  height: 34,
})

const points = computed(() => {
  const values = props.values.length === 0 ? [0] : props.values
  const source = values.length === 1 ? [values[0], values[0]] : values
  const max = Math.max(1, props.max)
  const count = source.length
  return source.map((value, index) => {
    const x = count <= 1 ? 0 : (index / (count - 1)) * 100
    const y = 30 - Math.min(1, Math.max(0, value / max)) * 28
    return [x, y] as const
  })
})

const linePath = computed(() =>
  points.value.map(([x, y], index) => `${index === 0 ? 'M' : 'L'}${x.toFixed(2)},${y.toFixed(2)}`).join(' '),
)

const areaPath = computed(() => {
  if (points.value.length === 0)
    return ''
  const first = points.value[0]
  const last = points.value[points.value.length - 1]
  return `${linePath.value} L${last[0].toFixed(2)},32 L${first[0].toFixed(2)},32 Z`
})
</script>

<template>
  <svg
    class="sparkline"
    viewBox="0 0 100 32"
    preserveAspectRatio="none"
    :style="{ height: `${height}px`, color }"
    aria-hidden="true"
  >
    <path class="sparkline-area" :d="areaPath" />
    <path class="sparkline-line" :d="linePath" />
  </svg>
</template>

<style scoped>
.sparkline {
  display: block;
  width: 100%;
  overflow: visible;
}

.sparkline-area {
  fill: currentColor;
  opacity: 0.11;
}

.sparkline-line {
  fill: none;
  stroke: currentColor;
  stroke-linecap: round;
  stroke-linejoin: round;
  stroke-width: 1.5;
  vector-effect: non-scaling-stroke;
}
</style>
