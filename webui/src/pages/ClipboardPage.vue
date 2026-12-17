<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { ClipboardEntry } from '@/bridge/contracts'
import BackButton from '@/components/chrome/BackButton.vue'
import { useAppStore } from '@/stores/app'
import { confirmAction, formatBytes } from '@/utils/tools'

const app = useAppStore()
const entries = ref<ClipboardEntry[]>([])
const search = ref('')
const typeFilter = ref('')
const selected = ref<ClipboardEntry | null>(null)
const message = ref('')
let timer: number | undefined

async function load() {
  try {
    const result = await rpc.invoke('clipboard.list', {
      search: search.value || undefined,
      type: typeFilter.value || undefined,
    })
    entries.value = result.items
    app.setClipboardStats(result.stats)
    if (selected.value) {
      selected.value = entries.value.find((entry) => entry.id === selected.value?.id) ?? null
    }
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function paste(entry: ClipboardEntry) {
  try {
    const result = await rpc.invoke('clipboard.paste', { id: entry.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    message.value = result.message
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function remove(entry: ClipboardEntry) {
  try {
    const result = await rpc.invoke('clipboard.delete', { id: entry.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    selected.value = null
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function clear(mode: 'all' | 'today' | 'yesterday' | 'daybefore') {
  const typeLabel = typeFilter.value === 'text' ? '文本' : typeFilter.value === 'image' ? '图片' : '全部'
  if (!await confirmAction(`清空「${mode}」的${typeLabel}记录？`, '清空剪贴板历史'))
    return
  try {
    const result = await rpc.invoke('clipboard.clear', {
      mode,
      type: typeFilter.value || undefined,
    })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    selected.value = null
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function exportHistory() {
  try {
    const result = await rpc.invoke('clipboard.export')
    if (!result.ok) ElMessage.warning(result.message)
    else if (result.message) ElMessage.success(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function imageDimensionText(entry: ClipboardEntry) {
  return entry.imageWidth && entry.imageHeight
    ? `${entry.imageWidth} × ${entry.imageHeight}`
    : '尺寸未知'
}

function imageSizeText(entry: ClipboardEntry) {
  return entry.imageBytes ? formatBytes(entry.imageBytes) : '大小未知'
}

function imageFileName(entry: ClipboardEntry) {
  if (!entry.imagePath) return '未知'
  const parts = entry.imagePath.split(/[\\/]/)
  return parts[parts.length - 1] || entry.imagePath
}

watch([search, typeFilter], () => void load())

onMounted(() => {
  void load()
  timer = window.setInterval(() => void load(), 1500)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})
</script>

<template>
  <section class="clipboard-page" data-testid="clipboard-page">
    <div class="toolbar">
      <el-input v-model="search" placeholder="搜索剪贴板内容" class="toolbar-search" clearable />
      <el-select v-model="typeFilter" class="toolbar-type">
        <el-option value="" label="全部类型" />
        <el-option value="text" label="文本" />
        <el-option value="image" label="图片" />
      </el-select>
      <span class="field-hint">清空：</span>
      <el-button size="small" @click="clear('today')">今天</el-button>
      <el-button size="small" @click="clear('yesterday')">昨天</el-button>
      <el-button size="small" @click="clear('daybefore')">前天</el-button>
      <el-button size="small" type="danger" @click="clear('all')">全部</el-button>
      <span v-if="message" class="field-hint">{{ message }}</span>
      <div class="toolbar-actions">
        <el-button size="small" @click="exportHistory">导出文本</el-button>
        <el-button size="small" @click="load">刷新</el-button>
        <BackButton />
      </div>
    </div>

    <div class="clipboard-grid">
      <div class="pane list-pane">
        <div class="pane-header">历史（{{ entries.length }}）</div>
        <div class="entry-list">
          <div
            v-for="entry in entries"
            :key="entry.id"
            class="entry"
            :class="{ active: selected?.id === entry.id }"
            @click="selected = entry"
          >
            <div class="entry-time">{{ entry.timestamp }}</div>
            <div v-if="entry.isImage" class="entry-image-meta">
              <span class="entry-image-tag">图片</span>
              <span>{{ imageDimensionText(entry) }}</span>
              <span>{{ imageSizeText(entry) }}</span>
              <span class="entry-image-hint">点击查看详情</span>
            </div>
            <div v-else class="entry-text">{{ entry.text }}</div>
            <div class="entry-actions">
              <el-button size="small" text @click.stop="paste(entry)">复制</el-button>
              <el-button size="small" text type="danger" @click.stop="remove(entry)">删除</el-button>
            </div>
          </div>
          <div v-if="entries.length === 0" class="empty">没有剪贴板记录</div>
        </div>
      </div>

      <div class="pane detail-pane">
        <div class="pane-header">详情</div>
        <template v-if="selected">
          <el-descriptions :column="1" border size="small">
            <el-descriptions-item label="时间">{{ selected.timestamp }}</el-descriptions-item>
            <el-descriptions-item label="类型">{{ selected.isImage ? '图片' : '文本' }}</el-descriptions-item>
            <template v-if="selected.isImage">
              <el-descriptions-item label="尺寸">{{ imageDimensionText(selected) }}</el-descriptions-item>
              <el-descriptions-item label="大小">{{ imageSizeText(selected) }}</el-descriptions-item>
              <el-descriptions-item label="文件名">{{ imageFileName(selected) }}</el-descriptions-item>
            </template>
          </el-descriptions>
          <div v-if="selected.isImage" class="detail-image">
            <img v-if="selected.imageUrl" :src="selected.imageUrl" alt="剪贴板图片" />
            <span v-else class="field-hint">{{ selected.imagePath }}</span>
          </div>
          <pre v-else class="detail-text">{{ selected.text }}</pre>
          <div class="actions">
            <el-button type="primary" @click="paste(selected)">复制到系统剪贴板</el-button>
            <el-button type="danger" @click="remove(selected)">删除</el-button>
          </div>
        </template>
        <div v-else class="empty">选择左侧一条记录查看详情</div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.clipboard-page {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-height: 0;
}

.toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}

.toolbar-search {
  flex: 1 1 140px;
  min-width: 120px;
  max-width: 240px;
}

.toolbar-type {
  width: 108px;
}

.toolbar-actions {
  display: flex;
  align-items: center;
  gap: 4px;
  margin-left: auto;
}

.toolbar .el-button + .el-button,
.toolbar-actions .el-button + .el-button,
.actions .el-button + .el-button {
  margin-left: 0;
}

.actions {
  display: flex;
  align-items: center;
  gap: 8px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.clipboard-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.05fr) minmax(0, 0.95fr);
  gap: 0;
}

.clipboard-grid > * {
  min-width: 0;
}

.pane {
  min-height: 520px;
}

.list-pane {
  padding-right: 8px;
}

.detail-pane {
  padding-left: 10px;
  border-left: 1px solid var(--border);
}

.pane-header {
  padding: 2px 0 6px;
  margin-bottom: 6px;
  border-bottom: 1px solid var(--border);
  color: var(--text-secondary);
  font-size: 13px;
  font-weight: 600;
}

.entry-list {
  display: flex;
  flex-direction: column;
  gap: 4px;
  max-height: 560px;
  overflow: auto;
}

.entry {
  padding: 6px 8px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  cursor: pointer;
}

.entry.active {
  border-color: var(--accent);
  background: var(--accent-soft);
}

.entry-time {
  color: var(--text-muted);
  font-size: 11px;
}

.entry-text {
  margin-top: 4px;
  max-height: 48px;
  overflow: hidden;
  color: var(--text-secondary);
  font-size: 12px;
  line-height: 1.5;
  overflow-wrap: anywhere;
}

.entry-image-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-top: 4px;
  color: var(--text-secondary);
  font-size: 12px;
}

.entry-image-tag {
  padding: 1px 6px;
  border-radius: 4px;
  background: var(--accent-soft);
  color: var(--accent);
  font-size: 11px;
}

.entry-image-hint {
  margin-left: auto;
  color: var(--text-muted);
  font-size: 11px;
}

.entry-actions {
  display: flex;
  justify-content: flex-end;
}

.detail-image img {
  max-width: 100%;
  max-height: 420px;
  margin: 8px 0;
  border-radius: var(--radius-sm);
}

.detail-text {
  max-height: 380px;
  margin: 8px 0;
  padding: 10px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
  color: var(--text);
  font-family: var(--font-mono);
  font-size: 12px;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  text-align: center;
}

@media (max-width: 720px) {
  .clipboard-grid {
    grid-template-columns: 1fr;
  }
}
</style>
