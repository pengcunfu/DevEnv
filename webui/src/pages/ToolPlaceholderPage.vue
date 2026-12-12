<script setup lang="ts">
import BackButton from '@/components/chrome/BackButton.vue'

const props = defineProps<{ id: string }>()
</script>

<template>
  <section class="tool-page" data-testid="tool-placeholder">
    <header class="page-header">
      <div class="page-heading">
        <h1>没有找到这个工具</h1>
        <p>请从顶部菜单重新打开需要的工具，或检查地址是否正确。</p>
      </div>
      <BackButton />
    </header>

    <el-card shadow="never" class="tool-card">
      <code>{{ props.id }}</code>
      <p>如果问题持续出现，请重启燧岚开发盒子后再试。</p>
    </el-card>
  </section>
</template>

<style scoped>
.tool-page {
  display: flex;
  flex-direction: column;
  gap: 16px;
  max-width: 860px;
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
  color: var(--text-secondary);
}

.tool-card {
  border-radius: var(--radius);
  color: var(--text-secondary);
  line-height: 1.7;
}

.tool-card code {
  color: var(--accent);
  font-family: 'Cascadia Code', Consolas, monospace;
}
</style>
