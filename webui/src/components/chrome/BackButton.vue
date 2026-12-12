<script setup lang="ts">
import { useRouter } from 'vue-router'

const props = withDefaults(defineProps<{ fallback?: string }>(), { fallback: '/' })
const router = useRouter()

/** 优先返回上一页；直接打开子页面没有历史时回退到 fallback。 */
function goBack() {
  const back = (window.history.state as { back?: unknown } | null)?.back
  if (typeof back === 'string' && back.length > 0)
    router.back()
  else
    void router.push(props.fallback)
}
</script>

<template>
  <button
    class="back-button"
    type="button"
    title="返回上一页"
    aria-label="返回上一页"
    data-testid="back-button"
    @click="goBack"
  >
    <svg viewBox="0 0 16 16" aria-hidden="true">
      <path d="M10 3.5 5.5 8l4.5 4.5" />
    </svg>
  </button>
</template>

<style scoped>
.back-button {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 30px;
  padding: 0;
  border: 1px solid transparent;
  border-radius: var(--radius-sm);
  background: transparent;
  color: var(--text-secondary);
  cursor: default;
}

.back-button:hover {
  border-color: var(--border);
  background: var(--hover);
  color: var(--text);
}

.back-button svg {
  width: 16px;
  height: 16px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1.7;
  stroke-linecap: round;
  stroke-linejoin: round;
}
</style>
