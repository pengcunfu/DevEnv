<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import BackButton from '@/components/chrome/BackButton.vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { UpdateStatus } from '@/bridge/contracts'
import { useAppStore } from '@/stores/app'
import { confirmAction } from '@/utils/tools'

const app = useAppStore()
const checking = ref(false)
const applyPending = ref(false)
const updateMessage = ref('')
const updateDetail = ref('')
const status = ref<UpdateStatus | null>(null)
let pollTimer: number | undefined

const pendingVersion = computed(() => status.value?.pendingVersion ?? null)
const downloading = computed(() => status.value?.downloading ?? false)
const readyToApply = computed(() => status.value?.readyToApply ?? false)
const canUpdate = computed(() => status.value?.canUpdate ?? true)
const downloadProgress = computed(() => Math.min(100, Math.max(0, status.value?.downloadProgress ?? 0)))
const updateError = computed(() => status.value?.error ?? '')

function stopPolling() {
  if (pollTimer !== undefined) {
    window.clearInterval(pollTimer)
    pollTimer = undefined
  }
}

async function refreshStatus() {
  try {
    status.value = await rpc.invoke('update.status')
  } catch {
    // 旧宿主没有该方法时保持当前状态
  }
}

function startPolling() {
  stopPolling()
  pollTimer = window.setInterval(async () => {
    await refreshStatus()
    const current = status.value
    if (current?.downloading) {
      updateMessage.value = `正在下载更新 ${current.downloadProgress}%`
      return
    }

    stopPolling()
    if (current?.readyToApply) {
      updateDetail.value = `新版本 v${current.pendingVersion ?? ''} 已下载完成，重启后生效。`
      updateMessage.value = '更新已下载完成'
    } else if (current?.error) {
      updateMessage.value = `下载更新失败：${current.error}`
      updateDetail.value = ''
    }
  }, 500)
}

async function checkUpdate() {
  checking.value = true
  try {
    const result = await rpc.invoke('update.check')
    await refreshStatus()
    updateMessage.value = result.message
    updateDetail.value = result.pendingVersion
      ? `当前 v${result.currentVersion ?? app.version}，新版本 v${result.pendingVersion}`
      : `当前 v${result.currentVersion ?? app.version}`
    if (!result.ok)
      ElMessage.warning(result.message)
    if (downloading.value)
      startPolling()
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error)
    updateMessage.value = `检查更新失败：${message}`
    updateDetail.value = ''
    ElMessage.error(updateMessage.value)
  } finally {
    checking.value = false
  }
}

async function downloadUpdate() {
  try {
    const result = await rpc.invoke('update.download')
    if (!result.ok) {
      ElMessage.warning(result.message)
      await refreshStatus()
      return
    }
    updateMessage.value = '正在下载更新…'
    updateDetail.value = ''
    await refreshStatus()
    startPolling()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function applyUpdate() {
  const confirmed = await confirmAction(
    '即将退出并重启应用以完成更新。未保存的编辑内容可能丢失，是否继续？',
    '燧岚开发盒子更新',
  )
  if (!confirmed) return

  applyPending.value = true
  try {
    const result = await rpc.invoke('update.apply')
    if (!result.ok) {
      applyPending.value = false
      ElMessage.error(result.message)
      return
    }
    updateMessage.value = result.message
  } catch (error) {
    applyPending.value = false
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openUrl(url: string) {
  try {
    const result = await rpc.invoke('shell.openUrl', { url })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openLogs() {
  try {
    const result = await rpc.invoke('shell.openLogs')
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(async () => {
  await refreshStatus()
  const current = status.value
  if (current?.downloading) {
    updateMessage.value = `正在下载更新 ${current.downloadProgress}%`
    startPolling()
  } else if (current?.readyToApply) {
    updateMessage.value = '更新已下载完成'
    updateDetail.value = `新版本 v${current.pendingVersion ?? ''} 已就绪，重启后生效。`
  } else if (current?.pendingVersion) {
    updateDetail.value = `发现新版本 v${current.pendingVersion}`
  }
})

onBeforeUnmount(stopPolling)
</script>

<template>
  <section class="about-page" data-testid="about-page">
    <header class="page-header">
      <div class="page-heading">
        <h1>关于与帮助</h1>
        <p>版本信息、运行环境与更新入口。</p>
      </div>
      <BackButton />
    </header>

    <div class="about-intro">
      <div class="brand">燧岚开发盒子</div>
      <p class="version">v{{ app.version }}</p>
      <p class="description">
        把开发环境、熔岩环境、常用 Windows 系统工具与实用小工具收进同一个窗口，
        并提供文件快速预览、截图 OCR、取色、语音输入与网页翻译。
      </p>
      <el-descriptions :column="2" border>
        <el-descriptions-item label="运行时">{{ app.info?.runtime ?? '未知' }}</el-descriptions-item>
        <el-descriptions-item label="当前主题">{{ app.theme === 'dark' ? '深色' : '浅色' }}</el-descriptions-item>
        <el-descriptions-item label="官网" :span="2">
          <a
            class="site-link"
            href="https://devenv.cn/"
            title="在默认浏览器中打开 devenv.cn"
            data-testid="open-site"
            @click.prevent="openUrl('https://devenv.cn/')"
          >
            devenv.cn
          </a>
        </el-descriptions-item>
      </el-descriptions>
    </div>

    <section class="about-section">
      <h2 class="section-title">更新与诊断</h2>
      <div class="about-actions">
        <el-button
          type="primary"
          :loading="checking"
          :disabled="downloading"
          data-testid="check-update"
          @click="checkUpdate"
        >
          检查更新
        </el-button>
        <el-button
          v-if="pendingVersion && !readyToApply"
          type="success"
          :loading="downloading"
          :disabled="!canUpdate"
          data-testid="download-update"
          @click="downloadUpdate"
        >
          {{ downloading ? `下载中 ${downloadProgress}%` : '下载更新' }}
        </el-button>
        <el-button
          v-else-if="readyToApply"
          type="success"
          :loading="applyPending"
          data-testid="apply-update"
          @click="applyUpdate"
        >
          重启并应用 v{{ pendingVersion }}
        </el-button>
        <el-button @click="openUrl('https://devenv.cn/')">打开官网</el-button>
        <el-button @click="openUrl('https://devenv.cn/guide/')">在线文档</el-button>
        <el-button @click="openLogs">打开日志目录</el-button>
      </div>

      <el-progress
        v-if="downloading"
        class="update-progress"
        :percentage="downloadProgress"
        :stroke-width="10"
        :text-inside="true"
      />

      <el-alert
        v-if="updateError && !downloading"
        class="update-result"
        type="error"
        :title="`更新失败：${updateError}`"
        show-icon
        :closable="false"
      />
      <el-alert
        v-else-if="updateMessage"
        class="update-result"
        :type="downloading ? 'info' : readyToApply || pendingVersion ? 'success' : 'info'"
        :title="updateMessage"
        :description="updateDetail"
        show-icon
        :closable="false"
      />

      <el-alert
        v-if="pendingVersion && !canUpdate"
        class="update-result"
        type="warning"
        title="当前安装不支持自动更新"
        description="开发构建、只读目录或旧版安装无法原地替换程序，请手动下载新版安装包。"
        show-icon
        :closable="false"
      >
        <el-button size="small" @click="openUrl('https://devenv.cn/downloads')">前往下载页</el-button>
      </el-alert>
    </section>
  </section>
</template>

<style scoped>
.about-page {
  display: flex;
  flex-direction: column;
  gap: 20px;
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

.about-intro {
  display: flex;
  flex-direction: column;
}

.brand {
  font-size: 26px;
  font-weight: 700;
}

.version {
  margin: 4px 0 14px;
  color: var(--accent);
  font-weight: 600;
}

.description {
  margin: 0 0 16px;
  max-width: 680px;
  color: var(--text-secondary);
  line-height: 1.75;
}

.about-section {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding-top: 18px;
  border-top: 1px solid var(--border);
}

.section-title {
  margin: 0;
  font-size: 15px;
  font-weight: 650;
}

.about-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.update-result {
  margin-top: 0;
}

.update-progress {
  margin-top: 0;
}
</style>
