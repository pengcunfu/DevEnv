<script setup lang="ts">
import { computed } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { CatalogGroup, CatalogItem } from '@/bridge/contracts'
import { useCatalogStore } from '@/stores/catalog'

const props = defineProps<{ group: string }>()
const router = useRouter()
const catalog = useCatalogStore()

/** 顶部菜单的工具分组；路由参数取不到时退回第一组。 */
const activeGroup = computed<CatalogGroup | undefined>(() =>
  catalog.groups.find(group => group.id === props.group) ?? catalog.groups[0],
)

const descriptions: Record<string, string> = {
  system: '常用 Windows 管理程序，点击卡片直接运行。',
  utility: '监控、窗口入口、文本、文件、图像与媒体小工具，按用途分组。',
  maintenance: '系统清理、网络修复与安全防护工具，按需调用。',
}

const description = computed(() =>
  activeGroup.value ? descriptions[activeGroup.value.id] ?? '' : '',
)

function itemCount(group: CatalogGroup) {
  return group.categories.reduce((total, category) => total + category.items.length, 0)
}

function openGroup(id: string) {
  if (id !== props.group)
    void router.push(`/catalog/${id}`)
}

async function run(item: CatalogItem) {
  try {
    if (item.action === 'route' && item.route) {
      await router.push(item.route)
      return
    }

    if (item.action === 'system') {
      const result = await rpc.invoke('system.run', { key: item.id })
      result.ok ? ElMessage.success(result.message || `已运行 ${item.title}`) : ElMessage.warning(result.message)
      return
    }

    if (item.action === 'translator') {
      await rpc.invoke('translator.open', { text: '' })
      return
    }

    if (item.action === 'aichat') {
      await rpc.invoke('aichat.open', {})
      return
    }

    if (item.action === 'clipboard') {
      await rpc.invoke('clipboard.open')
      return
    }

    if (item.action === 'tool') {
      const result = await rpc.invoke('tool.open', { id: item.id })
      if (result.ok) {
        ElMessage.success(result.message || `已打开 ${item.title}`)
      } else {
        ElMessage.info(`${item.title} 尚未迁移，先打开占位页`)
        await router.push(`/tools/${item.id}`)
      }
      return
    }

    await router.push(`/tools/${item.id}`)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <section class="catalog-page" data-testid="tool-catalog-page">
    <header class="catalog-header">
      <div class="catalog-heading">
        <h1>{{ activeGroup?.title ?? '工具目录' }}</h1>
        <p v-if="description">{{ description }}</p>
      </div>
      <div class="catalog-tabs" role="tablist" aria-label="工具分组">
        <button
          v-for="group in catalog.groups"
          :key="group.id"
          class="catalog-tab"
          :class="{ active: group.id === activeGroup?.id }"
          type="button"
          role="tab"
          :aria-selected="group.id === activeGroup?.id"
          :data-testid="`catalog-tab-${group.id}`"
          @click="openGroup(group.id)"
        >
          {{ group.title }}
          <span class="tab-count">{{ itemCount(group) }}</span>
        </button>
      </div>
    </header>

    <el-alert
      v-if="catalog.error"
      class="catalog-error"
      :title="catalog.error"
      type="error"
      show-icon
      :closable="false"
    />

    <el-skeleton v-if="catalog.loading && !catalog.groups.length" :rows="6" animated />

    <el-empty
      v-else-if="!activeGroup"
      description="没有可用的工具目录"
    />

    <div v-else class="catalog-body">
      <section
        v-for="category in activeGroup.categories"
        :key="category.name"
        class="catalog-section"
        :data-testid="`catalog-category-${category.name}`"
      >
        <div class="section-heading">
          <h2>{{ category.name }}</h2>
          <span class="section-count">{{ category.items.length }}</span>
        </div>
        <div class="tool-grid">
          <button
            v-for="item in category.items"
            :key="item.id"
            class="tool-card"
            type="button"
            :data-testid="`catalog-item-${item.id}`"
            @click="run(item)"
          >
            <span
              class="tool-icon"
              :style="{ background: `color-mix(in srgb, ${item.color} 16%, transparent)`, color: item.color }"
            >
              <img v-if="item.iconUrl" :src="item.iconUrl" alt="">
              <span v-else class="tool-glyph">{{ item.glyph || '•' }}</span>
            </span>
            <span class="tool-text">
              <span class="tool-title">{{ item.title }}</span>
              <span v-if="item.description" class="tool-description">{{ item.description }}</span>
            </span>
          </button>
        </div>
      </section>
    </div>
  </section>
</template>

<style scoped>
.catalog-page {
  display: flex;
  flex-direction: column;
  gap: 14px;
  max-width: 1180px;
  margin: 0 auto;
}

.catalog-header {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  justify-content: space-between;
  gap: 16px;
}

.catalog-heading h1 {
  margin: 0 0 6px;
  font-size: 22px;
  font-weight: 650;
}

.catalog-heading p {
  margin: 0;
  color: var(--text-secondary);
}

.catalog-tabs {
  display: inline-flex;
  gap: 4px;
  padding: 3px;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: var(--surface-alt);
}

.catalog-tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 30px;
  padding: 0 12px;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text-secondary);
  font: inherit;
  font-size: 13px;
  cursor: pointer;
}

.catalog-tab:hover {
  background: var(--hover);
  color: var(--text);
}

.catalog-tab.active {
  background: var(--surface);
  color: var(--accent);
  box-shadow: 0 1px 2px rgba(15, 23, 42, 0.08);
}

.tab-count {
  color: var(--text-muted);
  font-size: 11px;
}

.catalog-tab.active .tab-count {
  color: var(--accent);
}

.catalog-error {
  border-radius: var(--radius-sm);
}

.catalog-body {
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.catalog-section {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.section-heading {
  display: flex;
  align-items: center;
  gap: 6px;
}

.section-heading h2 {
  margin: 0;
  font-size: 12px;
  font-weight: 600;
  color: var(--text-secondary);
  letter-spacing: 0.02em;
}

.section-count {
  padding: 0 5px;
  border-radius: 999px;
  background: var(--surface-alt);
  color: var(--text-muted);
  font-size: 10px;
  line-height: 16px;
}

.tool-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 8px;
}

.tool-card {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  padding: 8px 10px;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: var(--surface);
  color: var(--text);
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition: border-color 0.15s ease, background 0.15s ease, transform 0.15s ease;
}

.tool-card:hover {
  border-color: var(--accent-soft-border);
  background: var(--surface-alt);
}

.tool-card:active {
  transform: translateY(1px);
}

.tool-icon {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 30px;
  border-radius: 7px;
}

.tool-icon img {
  width: 18px;
  height: 18px;
  object-fit: contain;
}

.tool-glyph {
  font-family: 'Segoe MDL2 Assets', 'Segoe Fluent Icons', sans-serif;
  font-size: 15px;
  line-height: 1;
}

.tool-text {
  display: flex;
  flex-direction: column;
  gap: 1px;
  min-width: 0;
}

.tool-title {
  overflow: hidden;
  font-size: 12px;
  font-weight: 600;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.tool-description {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

@media (max-width: 900px) {
  .tool-grid {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}

@media (max-width: 680px) {
  .tool-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 460px) {
  .tool-grid {
    grid-template-columns: 1fr;
  }
}
</style>
