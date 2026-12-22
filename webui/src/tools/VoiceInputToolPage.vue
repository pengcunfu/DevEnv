<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import ToolPage from '@/components/tools/ToolPage.vue'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const router = useRouter()
const sigxor = useSigXorSettingsStore()

const settings = computed(() => sigxor.settings)
const status = computed(() => sigxor.status)

const voiceOptions = [
  { value: 'right-alt', label: '右 Alt（默认）' },
  { value: 'left-alt', label: '左 Alt' },
  { value: 'right-ctrl', label: '右 Ctrl' },
  { value: 'left-ctrl', label: '左 Ctrl' },
  { value: 'caps-lock', label: 'Caps Lock' },
]

const languages = [
  { value: 'auto', label: '自动' },
  { value: 'zh-CN', label: '中文' },
  { value: 'en-US', label: 'English' },
  { value: 'yue', label: '粤语' },
  { value: 'ja', label: '日语' },
  { value: 'ko', label: '韩语' },
]

const shortcutLabel = computed(() =>
  voiceOptions.find((item) => item.value === settings.value?.voice.shortcut)?.label ?? '右 Alt（默认）',
)

let timer: number | undefined

onMounted(async () => {
  if (!sigxor.settings)
    await sigxor.load()
  await sigxor.loadStatus()
  timer = window.setInterval(() => void sigxor.loadStatus(), 2500)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})

async function startVoice() {
  try {
    const result = await rpc.invoke('sigxor.voice.start')
    result.ok ? ElMessage.info(result.message) : ElMessage.warning(result.message)
    await sigxor.loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function stopVoice() {
  try {
    const result = await rpc.invoke('sigxor.voice.stop')
    result.ok ? ElMessage.info(result.message) : ElMessage.warning(result.message)
    await sigxor.loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function save() {
  await sigxor.save()
}

function openServiceSettings() {
  void router.push({ path: '/settings', query: { tab: 'service' } })
}
</script>

<template>
  <ToolPage
    title="语音输入"
    description="按住语音键说话，松开后自动识别并把文字输入到光标处；识别全程在本机完成。"
    test-id="tool-voice-input"
  >
    <el-alert
      v-if="!status"
      type="info"
      :closable="false"
      show-icon
      title="正在读取语音服务状态…"
    />

    <template v-else>
      <el-card shadow="never" class="tool-card">
        <template #header>
          <div class="card-header">
            <span>服务状态</span>
            <el-tag
              :type="status.voiceProcessing ? 'warning' : status.voiceRunning ? 'success' : 'info'"
              effect="plain"
            >
              {{ status.voiceProcessing ? '正在识别' : status.voiceRunning ? '运行中' : '未运行' }}
            </el-tag>
          </div>
        </template>

        <div class="status-row">
          <div class="status-copy">
            <div class="status-title">{{ status.voiceStatus }}</div>
            <div class="field-hint">
              语音引擎：{{ status.voiceInstalled ? '已安装' : '未安装' }}；
              模型：{{ status.speechInstalled ? '已安装' : '未下载' }}；
              语音键：{{ shortcutLabel }}
            </div>
            <div class="field-hint">
              按住语音键超过长按阈值后松手结束录音；轻按一次开始录音，再按一次结束并识别。
            </div>
          </div>
          <div class="actions">
            <el-button
              type="primary"
              data-testid="voice-start"
              :disabled="!status.voiceInstalled || !status.speechInstalled || status.voiceRunning || status.voiceProcessing"
              @click="startVoice"
            >
              启动服务
            </el-button>
            <el-button
              data-testid="voice-stop"
              :disabled="!status.voiceRunning && !status.voiceProcessing"
              @click="stopVoice"
            >
              停止服务
            </el-button>
            <el-button
              v-if="!status.voiceInstalled || !status.speechInstalled"
              @click="openServiceSettings"
            >
              前往服务与模型
            </el-button>
          </div>
        </div>
      </el-card>

      <el-card v-if="settings" shadow="never" class="tool-card">
        <template #header><span>语音输入设置</span></template>
        <el-alert
          type="info"
          :closable="false"
          show-icon
          title="语音键在这里修改；区域截屏、文件预览与其他全局热键在「设置 → 快捷键」修改。"
        />
        <el-form label-width="190px" label-position="left" class="voice-form">
          <el-form-item label="语音输入键">
            <el-select v-model="settings.voice.shortcut" style="width: 280px" data-testid="voice-shortcut">
              <el-option
                v-for="option in voiceOptions"
                :key="option.value"
                :value="option.value"
                :label="option.label"
              />
            </el-select>
          </el-form-item>

          <el-form-item label="识别引擎">
            <el-select v-model="settings.voice.engine" style="width: 280px">
              <el-option value="sensevoice" label="SenseVoice（推荐）" />
            </el-select>
          </el-form-item>

          <el-form-item label="识别语言">
            <el-select v-model="settings.voice.language" style="width: 280px">
              <el-option
                v-for="item in languages"
                :key="item.value"
                :value="item.value"
                :label="item.label"
              />
            </el-select>
          </el-form-item>

          <el-form-item label="行为">
            <div class="checks">
              <el-checkbox v-model="settings.voice.useClipboard">使用剪贴板粘贴识别结果</el-checkbox>
              <el-checkbox v-model="settings.voice.autoStartService">启动后自动启动语音服务（模型已安装时）</el-checkbox>
              <el-checkbox v-model="settings.ui.showNotifications">显示操作通知</el-checkbox>
              <el-checkbox v-model="settings.voice.debugMode">调试模式（输出诊断日志）</el-checkbox>
              <el-checkbox v-model="settings.voice.saveAudioFiles">保存录音 WAV 到 Documents\FNSoftware\SigXor\Audio</el-checkbox>
            </div>
          </el-form-item>

          <el-form-item label="长按阈值（秒）">
            <el-input-number v-model="settings.voice.holdThresholdSeconds" :min="0.1" :max="5" :step="0.1" />
            <span class="field-hint inline">按住语音键超过该时长后松手结束录音</span>
          </el-form-item>

          <el-form-item label="输入延迟（秒）">
            <el-input-number v-model="settings.voice.typingDelay" :min="0" :max="2" :step="0.05" />
            <span class="field-hint inline">逐字输入时每个字符之间的间隔</span>
          </el-form-item>
        </el-form>

        <div class="form-actions">
          <el-button
            type="primary"
            :loading="sigxor.saving"
            data-testid="voice-save"
            @click="save"
          >
            保存设置
          </el-button>
          <span class="field-hint">保存后立即生效。</span>
        </div>
      </el-card>
    </template>
  </ToolPage>
</template>

<style scoped>
.card-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-weight: 600;
}

.status-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 20px;
}

.status-copy {
  min-width: 0;
  flex: 1;
}

.status-title {
  font-weight: 600;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  justify-content: flex-end;
}

.voice-form {
  margin-top: 12px;
  max-width: 760px;
}

.checks {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.field-hint {
  margin-top: 4px;
  color: var(--text-muted);
  font-size: 12px;
  line-height: 1.6;
}

.field-hint.inline {
  margin-top: 0;
  margin-left: 12px;
}

.form-actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 8px;
}
</style>
