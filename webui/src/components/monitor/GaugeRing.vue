<script setup lang="ts">
import { computed } from 'vue'
import { clampPercent } from '@/utils/monitor'

const props = withDefaults(defineProps<{
  value: number
  color?: string
  size?: number
}>(), {
  color: 'var(--accent)',
  size: 64,
})

const style = computed<Record<string, string>>(() => ({
  '--gauge-value': `${clampPercent(props.value)}%`,
  '--gauge-color': props.color,
  '--gauge-size': `${props.size}px`,
}))
</script>

<template>
  <div
    class="gauge-ring"
    :style="style"
    role="meter"
    :aria-valuenow="Math.round(value)"
    aria-valuemin="0"
    aria-valuemax="100"
  >
    <div class="gauge-hole">
      <slot />
    </div>
  </div>
</template>

<style scoped>
.gauge-ring {
  position: relative;
  flex: 0 0 auto;
  width: var(--gauge-size);
  height: var(--gauge-size);
  border-radius: 50%;
  background:
    conic-gradient(
      var(--gauge-color) 0 var(--gauge-value),
      var(--monitor-track) var(--gauge-value) 100%
    );
  transition: background 280ms ease;
}

.gauge-ring::before {
  position: absolute;
  inset: -3px;
  border: 1px solid var(--monitor-grid);
  border-radius: 50%;
  content: '';
}

.gauge-hole {
  position: absolute;
  inset: 5px;
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: 50%;
  background: var(--gauge-hole, var(--surface));
  box-shadow: inset 0 0 0 1px var(--monitor-grid);
}
</style>
