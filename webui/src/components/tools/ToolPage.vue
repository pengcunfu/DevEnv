<script setup lang="ts">
import BackButton from '@/components/chrome/BackButton.vue'

defineProps<{
  title: string
  description?: string
  testId: string
}>()
</script>

<template>
  <section class="tool-page" :data-testid="testId">
    <header class="page-header">
      <div class="page-heading">
        <h1>{{ title }}</h1>
        <p v-if="description">{{ description }}</p>
      </div>
      <BackButton />
    </header>
    <slot />
  </section>
</template>

<style scoped>
.tool-page {
  display: flex;
  flex-direction: column;
  gap: 14px;
  max-width: 1180px;
  margin: 0 auto;
}

.page-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 10px;
}

.page-heading {
  flex: 1;
  min-width: 0;
}

.page-header h1 {
  margin: 0 0 6px;
  font-size: 22px;
  font-weight: 650;
}

.page-header p {
  margin: 0;
  max-width: 820px;
  color: var(--text-secondary);
  line-height: 1.6;
}
</style>
