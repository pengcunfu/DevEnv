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
    <svg viewBox="0 0 1024 1024" aria-hidden="true">
      <path
        d="M947.4 864C893.2 697.7 736.2 578.9 551 575.5c-23.1-0.4-44.9 0.1-65.6 1.5v164.3c0.1 0.5 0.2 1 0.2 1.5 0 4-3.3 7.3-7.3 7.3-2.7 0-5-1.4-6.2-3.5v0.7L68.8 465.4h2.1c-4 0-7.3-3.3-7.3-7.3 0-2.9 1.7-5.4 4.1-6.6L472 169v0.7c1.3-2.1 3.6-3.5 6.2-3.5 4 0 7.3 3.3 7.3 7.3 0 0.5-0.1 1-0.2 1.5v159.4c18.5-0.9 37.9-1.2 58.3-0.8 230.1 3.9 416.7 196.9 416.7 427.1 0.1 35.5-4.5 70.2-12.9 103.3z m-462-704.4v0.2h-0.4l0.4-0.2z m0 596.9l-0.3-0.2h0.3v0.2z"
      />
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
  fill: currentColor;
}
</style>
