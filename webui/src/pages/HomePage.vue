<script setup lang="ts">
import { computed, onActivated, onBeforeUnmount, onDeactivated, onMounted, reactive, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { SystemMonitorSettings, SystemMonitorSnapshot } from '@/bridge/contracts'
import GaugeRing from '@/components/monitor/GaugeRing.vue'
import Sparkline from '@/components/monitor/Sparkline.vue'
import WindowsTabs from '@/components/ui/WindowsTabs.vue'
import {
  clampPercent,
  formatBytes,
  formatClock,
  formatCount,
  formatDateTime,
  formatGpuClock,
  formatGpuMemory,
  formatGpuName,
  formatLatency,
  formatPercent,
  formatRate,
  formatRateCount,
  formatSeconds,
  formatUptime,
  usageColor,
  usageLevel,
} from '@/utils/monitor'

type MonitorSettingKey =
  | 'showCpu'
  | 'showMemory'
  | 'showDisk'
  | 'showGpu'
  | 'showPartitions'
  | 'showPerCore'
  | 'showNetwork'
  | 'showTopProcess'
  | 'showCounters'
  | 'showSystemDetail'
  | 'showRuntime'

type MonitorTabName = 'overview' | 'cpu' | 'memory' | 'disk' | 'network' | 'gpu' | 'system'

interface SettingItem {
  key: MonitorSettingKey
  title: string
  description: string
}

const DEFAULT_SETTINGS: SystemMonitorSettings = {
  showCpu: true,
  showMemory: true,
  showDisk: true,
  showGpu: true,
  showPartitions: true,
  showPerCore: true,
  showNetwork: true,
  showTopProcess: true,
  showCounters: true,
  showSystemDetail: true,
  showRuntime: true,
  refreshIntervalMs: 1000,
}

const settingItems: SettingItem[] = [
  { key: 'showCpu', title: '处理器', description: '总占用、用户 / 系统占比与每核负载' },
  { key: 'showMemory', title: '内存', description: '已用、可用、提交内存与系统缓存' },
  { key: 'showDisk', title: '磁盘', description: '系统盘容量、读写速率与活动率' },
  { key: 'showGpu', title: '显卡', description: '使用率、显存、温度、功耗与风扇' },
  { key: 'showPartitions', title: '其他分区', description: '系统盘之外的分区用量' },
  { key: 'showPerCore', title: '每核负载', description: '每个逻辑处理器的实时柱状图' },
  { key: 'showNetwork', title: '网络', description: '上下行速率、包速率与网卡地址' },
  { key: 'showTopProcess', title: '进程亮点', description: 'CPU 最忙与内存最大的进程' },
  { key: 'showCounters', title: '系统统计', description: '进程、线程与句柄数量' },
  { key: 'showSystemDetail', title: '系统细节', description: '提交内存、缓存、切换与中断' },
  { key: 'showRuntime', title: '运行信息', description: '运行时长、开机时间与电池状态' },
]

const refreshOptions = [
  { label: '0.5 秒', value: 500 },
  { label: '1 秒', value: 1000 },
  { label: '2 秒', value: 2000 },
  { label: '3 秒', value: 3000 },
  { label: '5 秒', value: 5000 },
]

const MAX_HISTORY = 60
const router = useRouter()
const snapshot = ref<SystemMonitorSnapshot | null>(null)
const settings = ref<SystemMonitorSettings>({ ...DEFAULT_SETTINGS })
const settingsOpen = ref(false)
const activeTab = ref<MonitorTabName>('overview')
const busy = ref(false)
const streaming = ref(false)
const error = ref('')
const lastUpdated = ref('')
const active = ref(false)
const initialized = ref(false)
const history = reactive({
  cpu: [] as number[],
  memory: [] as number[],
  down: [] as number[],
  up: [] as number[],
})

let saveTimer: number | undefined
let unsubscribeStream: (() => void) | undefined

const cpu = computed(() => snapshot.value?.cpu ?? null)
const memory = computed(() => snapshot.value?.memory ?? null)
const disk = computed(() => snapshot.value?.disk ?? null)
const network = computed(() => snapshot.value?.network ?? null)
const gpu = computed(() => snapshot.value?.gpu ?? null)
const counters = computed(() => snapshot.value?.counters ?? null)
const runtime = computed(() => snapshot.value?.runtime ?? null)
const topProcess = computed(() => snapshot.value?.topProcess ?? null)
const hasGpu = computed(() => Boolean(gpu.value))

const cpuColor = computed(() => usageColor(cpu.value?.usagePercent, 'var(--monitor-cpu)'))
const memoryColor = computed(() => usageColor(memory.value?.usagePercent, 'var(--monitor-memory)'))
const diskColor = computed(() => usageColor(disk.value?.usagePercent, 'var(--monitor-disk)'))
const gpuColor = computed(() => usageColor(gpu.value?.usagePercent, 'var(--monitor-gpu)'))

const networkMax = computed(() => {
  const values = [...history.down, ...history.up, 1024]
  return Math.max(...values) * 1.15
})

const cpuFrequencyLabel = computed(() => {
  const mhz = cpu.value?.frequencyMhz ?? 0
  return mhz > 0 ? `${(mhz / 1000).toFixed(2)} GHz` : '频率未知'
})

const maxCoreIndex = computed(() => {
  const values = cpu.value?.perCorePercent ?? []
  let index = -1
  let max = 0
  values.forEach((value, position) => {
    if (value > max) {
      max = value
      index = position
    }
  })
  return index
})

const partitions = computed(() =>
  settings.value.showPartitions ? disk.value?.otherPartitions ?? [] : [],
)

const vramPercent = computed(() => {
  const used = gpu.value?.memoryUsedMb ?? 0
  const total = gpu.value?.memoryTotalMb ?? 0
  return total > 0 ? clampPercent(used / total * 100) : 0
})

const topMemoryPercent = computed(() => {
  const used = topProcess.value?.memory?.memoryBytes ?? 0
  const total = memory.value?.totalBytes ?? 0
  return total > 0 ? clampPercent(used / total * 100) : 0
})

const batteryLabel = computed(() => {
  const value = runtime.value
  if (!value || value.batteryPercent == null)
    return ''
  const state = value.batteryCharging ? ' · 接通电源' : ''
  const left = value.batterySecondsLeft
    ? ` · 剩余 ${formatSeconds(value.batterySecondsLeft)}`
    : ''
  return `${value.batteryPercent}%${state}${left}`
})

const showSystemPanel = computed(() =>
  settings.value.showCounters
  || settings.value.showSystemDetail
  || settings.value.showRuntime,
)

const availableTabs = computed<{ name: MonitorTabName; label: string }[]>(() => {
  const tabs: { name: MonitorTabName; label: string }[] = [{ name: 'overview', label: '概览' }]
  if (settings.value.showCpu && cpu.value)
    tabs.push({ name: 'cpu', label: '处理器' })
  if (settings.value.showMemory && memory.value)
    tabs.push({ name: 'memory', label: '内存' })
  if (settings.value.showDisk && disk.value)
    tabs.push({ name: 'disk', label: '磁盘' })
  if (settings.value.showNetwork && network.value)
    tabs.push({ name: 'network', label: '网络' })
  if (settings.value.showGpu && gpu.value)
    tabs.push({ name: 'gpu', label: '显卡' })
  if (settings.value.showTopProcess || showSystemPanel.value)
    tabs.push({ name: 'system', label: '进程与系统' })
  return tabs
})

watch(availableTabs, (tabs) => {
  if (!tabs.some(tab => tab.name === activeTab.value))
    activeTab.value = 'overview'
})

function applySettings(raw: SystemMonitorSettings | null) {
  settings.value = {
    ...DEFAULT_SETTINGS,
    ...(raw ?? {}),
  }
  settings.value.refreshIntervalMs = Math.min(
    10_000,
    Math.max(500, Number(settings.value.refreshIntervalMs) || 1000),
  )
}

function pushHistory(data: SystemMonitorSnapshot) {
  history.cpu.push(clampPercent(data.cpu.usagePercent))
  history.memory.push(clampPercent(data.memory.usagePercent))
  history.down.push(Math.max(0, data.network.downloadBytesPerSecond))
  history.up.push(Math.max(0, data.network.uploadBytesPerSecond))
  for (const values of [history.cpu, history.memory, history.down, history.up]) {
    if (values.length > MAX_HISTORY)
      values.splice(0, values.length - MAX_HISTORY)
  }
}

function applySnapshot(data: SystemMonitorSnapshot) {
  snapshot.value = data
  error.value = ''
  lastUpdated.value = formatClock(data.timestamp)
  pushHistory(data)
}

function onStreamSnapshot(data: SystemMonitorSnapshot) {
  streaming.value = true
  applySnapshot(data)
}

async function loadSnapshot() {
  if (busy.value)
    return
  busy.value = true
  try {
    applySnapshot(await rpc.invoke('monitor.snapshot'))
  }
  catch (reason) {
    error.value = `系统监控数据读取失败：${reason instanceof Error ? reason.message : String(reason)}`
  }
  finally {
    busy.value = false
  }
}

/** 订阅宿主推送；采样节奏由宿主掌握，界面不再逐秒调用 bridge。 */
async function startStream() {
  // 窗口隐藏时不采样：nvidia-smi 与进程快照都不该在后台空转。
  if (!active.value || document.hidden)
    return
  if (!unsubscribeStream)
    unsubscribeStream = rpc.on('monitor.snapshot', onStreamSnapshot)

  try {
    const result = await rpc.invoke('monitor.stream.start', {
      intervalMs: settings.value.refreshIntervalMs,
    })
    streaming.value = result.ok
    if (!result.ok)
      error.value = result.message
  }
  catch (reason) {
    streaming.value = false
    error.value = `无法开启系统监控推送：${reason instanceof Error ? reason.message : String(reason)}`
    return
  }

  // 首帧由宿主立刻推出；万一事件还没到，先拉一次兜底，避免首页空着。
  if (!snapshot.value)
    void loadSnapshot()
}

async function stopStream() {
  streaming.value = false
  unsubscribeStream?.()
  unsubscribeStream = undefined
  try {
    await rpc.invoke('monitor.stream.stop')
  }
  catch {
    // 页面卸载 / 宿主退出时停止指令可能已经发不出去
  }
}

/** 改推送间隔：先停再开，新频率立刻生效。 */
async function restartStream() {
  if (!active.value)
    return
  try {
    await rpc.invoke('monitor.stream.stop')
  }
  catch {
    // 忽略：紧接着的 start 会自己校验状态
  }
  await startStream()
}

async function loadSettings() {
  try {
    applySettings(await rpc.invoke('monitor.settings.get'))
  }
  catch {
    applySettings(null)
  }
}

async function initialize() {
  if (initialized.value)
    return
  initialized.value = true
  await loadSettings()
  await startStream()
}

function manualRefresh() {
  void loadSnapshot()
}

function onVisibilityChange() {
  if (document.visibilityState === 'visible') {
    if (active.value)
      void startStream()
    return
  }

  // 页面不可见时让宿主停下采样，避免 nvidia-smi 等昂贵查询在后台空转。
  void stopStream()
}

async function persistSettings(notify: boolean) {
  try {
    const result = await rpc.invoke('monitor.settings.save', settings.value)
    if (!result.ok)
      ElMessage.warning(result.message)
    else if (notify)
      ElMessage.success(result.message)
  }
  catch (reason) {
    ElMessage.error(reason instanceof Error ? reason.message : String(reason))
  }
}

function queueSave(notify = false) {
  if (saveTimer !== undefined)
    window.clearTimeout(saveTimer)
  saveTimer = window.setTimeout(() => {
    saveTimer = undefined
    void persistSettings(notify)
  }, 300)
}

function updateSetting(key: MonitorSettingKey, value: boolean) {
  settings.value[key] = value
  queueSave()
}

function onRefreshChange(value: string | number | boolean) {
  settings.value.refreshIntervalMs = Number(value)
  void restartStream()
  queueSave()
}

function resetSettings() {
  applySettings({ ...DEFAULT_SETTINGS })
  void restartStream()
  queueSave(true)
}

function coreBarClass(value: number) {
  return `is-${usageLevel(value)}`
}

function coreHeight(value: number) {
  return value <= 0 ? '0%' : `${Math.max(3, clampPercent(value))}%`
}

function go(route: string) {
  void router.push(route)
}

onMounted(() => {
  active.value = true
  document.addEventListener('visibilitychange', onVisibilityChange)
  void initialize()
})

onActivated(() => {
  active.value = true
  if (initialized.value)
    void startStream()
})

onDeactivated(() => {
  active.value = false
  void stopStream()
})

onBeforeUnmount(() => {
  active.value = false
  void stopStream()
  if (saveTimer !== undefined)
    window.clearTimeout(saveTimer)
  document.removeEventListener('visibilitychange', onVisibilityChange)
})
</script>

<template>
  <section class="monitor-page" data-testid="system-monitor-page">
    <header class="monitor-header">
      <div class="monitor-heading">
        <div class="eyebrow">
          <span class="live-dot" :class="{ active }" />
          SYSTEM MONITOR
        </div>
        <div class="title-line">
          <h1>系统监控</h1>
          <span class="host-chip">{{ snapshot?.hostname || '本机' }}</span>
        </div>
        <p>处理器、内存、磁盘、网络与进程的实时状态，由宿主主动推送。</p>
      </div>

      <div class="header-actions">
        <span class="updated-chip" :class="{ sampling: busy, paused: !streaming }">
          <span class="updated-dot" />
          {{
            busy
              ? '正在采样'
              : snapshot
                ? `更新于 ${lastUpdated || '--:--:--'}`
                : '正在连接'
          }}
        </span>
        <el-button
          size="small"
          :loading="busy"
          data-testid="monitor-refresh-button"
          @click="manualRefresh"
        >
          刷新
        </el-button>
        <el-button
          size="small"
          type="primary"
          plain
          data-testid="monitor-settings-button"
          @click="settingsOpen = true"
        >
          显示项
        </el-button>
      </div>
    </header>

    <el-alert
      v-if="error"
      :title="error"
      type="error"
      show-icon
      :closable="false"
    />
    <el-alert
      v-else-if="snapshot?.statusHint"
      :title="snapshot.statusHint"
      type="warning"
      show-icon
      :closable="false"
    />

    <div v-if="!snapshot" class="monitor-empty">
      <el-skeleton v-if="!error" :rows="6" animated />
      <el-empty v-else description="暂时无法读取系统监控数据">
        <el-button type="primary" @click="manualRefresh">重新连接</el-button>
      </el-empty>
    </div>

    <template v-else>
      <WindowsTabs v-model="activeTab" class="monitor-tabs">
        <el-tab-pane label="概览" name="overview">
          <div class="metric-grid">
        <article
          v-if="settings.showCpu && cpu"
          class="metric-card"
          style="--metric-color: var(--monitor-cpu)"
          data-testid="monitor-cpu-card"
        >
          <div class="metric-head">
            <span>处理器</span>
            <span class="metric-tag">CPU</span>
          </div>
          <div class="metric-body">
            <GaugeRing :value="cpu.usagePercent" :color="cpuColor">
              <span class="gauge-value" data-testid="monitor-cpu-value">
                {{ formatPercent(cpu.usagePercent) }}<small>%</small>
              </span>
            </GaugeRing>
            <div class="metric-copy">
              <strong>{{ cpu.logicalCores }} <small>线程</small></strong>
              <span>{{ cpu.physicalCores }} 核 · {{ cpuFrequencyLabel }}</span>
              <span>用户 {{ formatPercent(cpu.userPercent) }}% · 系统 {{ formatPercent(cpu.systemPercent) }}%</span>
            </div>
          </div>
          <Sparkline
            :values="history.cpu"
            :max="100"
            :color="cpuColor"
            :height="30"
          />
        </article>

        <article
          v-if="settings.showMemory && memory"
          class="metric-card"
          style="--metric-color: var(--monitor-memory)"
          data-testid="monitor-memory-card"
        >
          <div class="metric-head">
            <span>内存</span>
            <span class="metric-tag">RAM</span>
          </div>
          <div class="metric-body">
            <GaugeRing :value="memory.usagePercent" :color="memoryColor">
              <span class="gauge-value" data-testid="monitor-memory-value">
                {{ formatPercent(memory.usagePercent) }}<small>%</small>
              </span>
            </GaugeRing>
            <div class="metric-copy">
              <strong>{{ formatBytes(memory.usedBytes) }}</strong>
              <span>共 {{ formatBytes(memory.totalBytes) }}</span>
              <span>可用 {{ formatBytes(memory.availableBytes) }}</span>
            </div>
          </div>
          <Sparkline
            :values="history.memory"
            :max="100"
            :color="memoryColor"
            :height="30"
          />
        </article>

        <article
          v-if="settings.showDisk && disk"
          class="metric-card"
          style="--metric-color: var(--monitor-disk)"
          data-testid="monitor-disk-card"
        >
          <div class="metric-head">
            <span>系统盘</span>
            <span class="metric-tag">{{ disk.systemDrive || 'C:' }}</span>
          </div>
          <div class="metric-body">
            <GaugeRing :value="disk.usagePercent" :color="diskColor">
              <span class="gauge-value" data-testid="monitor-disk-value">
                {{ formatPercent(disk.usagePercent) }}<small>%</small>
              </span>
            </GaugeRing>
            <div class="metric-copy">
              <strong>{{ formatBytes(disk.usedBytes) }}</strong>
              <span>共 {{ formatBytes(disk.totalBytes) }}</span>
              <span>可用 {{ formatBytes(disk.freeBytes) }}</span>
            </div>
          </div>
          <div class="mini-io">
            <span>读 {{ formatRate(disk.readBytesPerSecond) }}</span>
            <span>写 {{ formatRate(disk.writeBytesPerSecond) }}</span>
          </div>
        </article>

        <article
          v-if="settings.showNetwork && network"
          class="metric-card network-card"
          style="--metric-color: var(--monitor-network)"
          data-testid="monitor-network-card"
        >
          <div class="metric-head">
            <span>网络</span>
            <span class="metric-tag">NET</span>
          </div>
          <div class="network-rates">
            <div class="network-rate">
              <span>下载</span>
              <strong data-testid="monitor-network-down">
                {{ formatRate(network.downloadBytesPerSecond) }}
              </strong>
              <Sparkline
                :values="history.down"
                :max="networkMax"
                color="var(--monitor-network)"
                :height="20"
              />
            </div>
            <div class="network-rate upload">
              <span>上传</span>
              <strong data-testid="monitor-network-up">
                {{ formatRate(network.uploadBytesPerSecond) }}
              </strong>
              <Sparkline
                :values="history.up"
                :max="networkMax"
                color="var(--monitor-network)"
                :height="20"
              />
            </div>
          </div>
          <div class="network-caption">
            {{ network.interfaceName || '未连接' }}<template v-if="network.ipv4"> · {{ network.ipv4 }}</template>
          </div>
        </article>
          </div>

          <div class="overview-summary">
            <div v-if="settings.showTopProcess" class="summary-tile">
              <span>CPU 最忙</span>
              <strong>{{ topProcess?.cpu ? topProcess.cpu.name : '等待采样…' }}</strong>
              <small v-if="topProcess?.cpu">
                PID {{ topProcess.cpu.processId }} · {{ formatPercent(topProcess.cpu.cpuPercent) }}%
              </small>
              <small v-else>每 2 秒采样一次</small>
            </div>
            <div v-if="settings.showTopProcess" class="summary-tile">
              <span>内存最大</span>
              <strong>{{ topProcess?.memory ? topProcess.memory.name : '等待采样…' }}</strong>
              <small v-if="topProcess?.memory">
                PID {{ topProcess.memory.processId }} · {{ formatBytes(topProcess.memory.memoryBytes) }}
              </small>
              <small v-else>每 2 秒采样一次</small>
            </div>
            <div v-if="settings.showCounters" class="summary-tile">
              <span>系统进程</span>
              <strong>{{ formatCount(counters?.processCount) }}</strong>
              <small>
                {{ formatCount(counters?.threadCount) }} 线程 · {{ formatCount(counters?.handleCount) }} 句柄
              </small>
            </div>
            <div v-if="settings.showRuntime" class="summary-tile">
              <span>运行时长</span>
              <strong>{{ formatUptime(runtime?.uptimeSeconds) }}</strong>
              <small>开机 {{ formatDateTime(runtime?.bootTime) }}</small>
            </div>
            <div v-if="settings.showGpu" class="summary-tile">
              <span>显卡</span>
              <strong>{{ gpu ? `${formatPercent(gpu.usagePercent)}%` : '未检测到' }}</strong>
              <small v-if="gpu">
                显存 {{ formatGpuMemory(gpu.memoryUsedMb) }} / {{ formatGpuMemory(gpu.memoryTotalMb) }}
              </small>
              <small v-else>需要 NVIDIA 显卡</small>
            </div>
            <div v-if="settings.showNetwork" class="summary-tile">
              <span>网络</span>
              <strong>↓ {{ formatRate(network?.downloadBytesPerSecond) }}</strong>
              <small>
                ↑ {{ formatRate(network?.uploadBytesPerSecond) }} · {{ network?.interfaceName || '未连接' }}
              </small>
            </div>
          </div>
        </el-tab-pane>

        <el-tab-pane v-if="settings.showCpu && cpu" label="处理器" name="cpu">
        <section class="panel cpu-panel tab-panel">
          <header class="panel-head">
            <div>
              <h2>处理器负载</h2>
              <p>{{ cpu.name }}</p>
            </div>
            <span class="panel-badge">{{ cpu.logicalCores }} 线程</span>
          </header>

          <div class="cpu-summary">
            <div>
              <span>用户</span>
              <strong>{{ formatPercent(cpu.userPercent) }}<small>%</small></strong>
            </div>
            <div>
              <span>系统</span>
              <strong>{{ formatPercent(cpu.systemPercent) }}<small>%</small></strong>
            </div>
            <div>
              <span>基础频率</span>
              <strong>{{ cpuFrequencyLabel }}</strong>
            </div>
            <div>
              <span>最高核心</span>
              <strong>{{ formatPercent(cpu.maxCorePercent) }}<small>%</small></strong>
            </div>
          </div>

          <div v-if="settings.showPerCore" class="core-block" data-testid="monitor-percore">
            <div class="core-head">
              <span>每核负载</span>
              <span>{{ cpu.physicalCores }} 核 / {{ cpu.logicalCores }} 线程</span>
            </div>
            <div class="core-bars">
              <div
                v-for="(value, index) in cpu.perCorePercent"
                :key="index"
                class="core-bar"
                :class="[coreBarClass(value), { 'is-max': index === maxCoreIndex }]"
                :title="`核心 ${index + 1} · ${formatPercent(value)}%`"
              >
                <span :style="{ height: coreHeight(value) }" />
              </div>
            </div>
          </div>

          <footer class="panel-foot">
            <span>中断 {{ formatRateCount(cpu.interruptsPerSecond) }}/s</span>
            <span>上下文切换 {{ formatRateCount(cpu.contextSwitchesPerSecond) }}/s</span>
          </footer>
        </section>
        </el-tab-pane>

        <el-tab-pane v-if="settings.showMemory && memory" label="内存" name="memory">
        <section class="panel tab-panel">
          <header class="panel-head">
            <div>
              <h2>内存</h2>
              <p>物理内存与提交空间</p>
            </div>
            <span class="panel-badge">{{ formatPercent(memory.usagePercent) }}%</span>
          </header>

          <div class="usage-bar">
            <span
              :style="{
                width: `${clampPercent(memory.usagePercent)}%`,
                background: memoryColor,
              }"
            />
          </div>
          <div class="usage-caption">
            <strong>{{ formatBytes(memory.usedBytes) }}</strong>
            <span>已用 / 共 {{ formatBytes(memory.totalBytes) }}</span>
          </div>

          <div class="stat-grid">
            <div class="stat">
              <span>可用</span>
              <strong>{{ formatBytes(memory.availableBytes) }}</strong>
            </div>
            <div class="stat">
              <span>提交内存</span>
              <strong>{{ formatBytes(memory.commitUsedBytes) }}</strong>
              <small>/ {{ formatBytes(memory.commitLimitBytes) }}</small>
            </div>
            <div class="stat">
              <span>系统缓存</span>
              <strong>{{ formatBytes(memory.cacheBytes) }}</strong>
            </div>
            <div class="stat">
              <span>交换分区</span>
              <strong v-if="memory.swapTotalBytes > 0">
                {{ formatBytes(memory.swapUsedBytes) }}
              </strong>
              <strong v-else>未启用</strong>
              <small v-if="memory.swapTotalBytes > 0">/ {{ formatBytes(memory.swapTotalBytes) }}</small>
            </div>
          </div>
        </section>
        </el-tab-pane>

        <el-tab-pane v-if="settings.showNetwork && network" label="网络" name="network">
        <section class="panel network-panel tab-panel">
          <header class="panel-head">
            <div>
              <h2>网络流量</h2>
              <p>
                {{ network.interfaceName || '未连接' }}
                <template v-if="network.ipv4"> · {{ network.ipv4 }}</template>
              </p>
            </div>
            <button class="text-action" type="button" @click="go('/tools/ports')">
              端口管理
            </button>
          </header>

          <div class="network-stats">
            <div class="network-stat">
              <span>下载</span>
              <strong>{{ formatRate(network.downloadBytesPerSecond) }}</strong>
              <small>累计 {{ formatBytes(network.totalReceivedBytes) }}</small>
            </div>
            <div class="network-stat">
              <span>上传</span>
              <strong>{{ formatRate(network.uploadBytesPerSecond) }}</strong>
              <small>累计 {{ formatBytes(network.totalSentBytes) }}</small>
            </div>
            <div class="network-stat">
              <span>包速率</span>
              <strong>{{ formatRateCount(network.packetsReceivedPerSecond) }}/s</strong>
              <small>发送 {{ formatRateCount(network.packetsSentPerSecond) }}/s</small>
            </div>
            <div class="network-stat">
              <span>错误 / 丢包</span>
              <strong>{{ formatCount(network.errorCount) }} / {{ formatCount(network.dropCount) }}</strong>
              <small>自开机累计</small>
            </div>
          </div>

          <div class="network-trend">
            <div>
              <div class="trend-head">
                <span>下载趋势</span>
                <span>最近 {{ history.down.length }} 次采样</span>
              </div>
              <Sparkline
                :values="history.down"
                :max="networkMax"
                color="var(--monitor-network)"
                :height="52"
              />
            </div>
            <div>
              <div class="trend-head">
                <span>上传趋势</span>
                <span>{{ formatRate(network.uploadBytesPerSecond) }}</span>
              </div>
              <Sparkline
                :values="history.up"
                :max="networkMax"
                color="var(--monitor-network)"
                :height="52"
              />
            </div>
          </div>
        </section>
        </el-tab-pane>

        <el-tab-pane v-if="settings.showDisk && disk" label="磁盘" name="disk">
        <section class="panel tab-panel">
          <header class="panel-head">
            <div>
              <h2>磁盘</h2>
              <p>
                {{ disk.systemDrive || 'C:' }}
                <template v-if="disk.label"> · {{ disk.label }}</template>
              </p>
            </div>
            <button class="text-action" type="button" @click="go('/tools/disk-cleaner')">
              C 盘清理
            </button>
          </header>

          <div class="disk-main">
            <GaugeRing :value="disk.usagePercent" :color="diskColor" :size="78">
              <span class="gauge-value">{{ formatPercent(disk.usagePercent) }}<small>%</small></span>
            </GaugeRing>
            <div class="disk-copy">
              <strong>{{ formatBytes(disk.usedBytes) }} <span>/ {{ formatBytes(disk.totalBytes) }}</span></strong>
              <span>可用 {{ formatBytes(disk.freeBytes) }}</span>
              <span v-if="disk.ioAvailable">活动率 {{ formatPercent(disk.activityPercent) }}%</span>
              <span v-else>性能计数器不可用</span>
            </div>
          </div>

          <div class="io-grid">
            <div>
              <span>读取</span>
              <strong>{{ formatRate(disk.readBytesPerSecond) }}</strong>
              <small>延迟 {{ formatLatency(disk.readLatencyMs) }}</small>
            </div>
            <div>
              <span>写入</span>
              <strong>{{ formatRate(disk.writeBytesPerSecond) }}</strong>
              <small>延迟 {{ formatLatency(disk.writeLatencyMs) }}</small>
            </div>
          </div>

          <div v-if="partitions.length > 0" class="partition-list">
            <div class="partition-title">其他分区</div>
            <div v-for="partition in partitions" :key="partition.name" class="partition-row">
              <div class="partition-name">
                <strong>{{ partition.name }}</strong>
                <span>{{ partition.label || formatBytes(partition.totalBytes) }}</span>
              </div>
              <div class="mini-bar">
                <span
                  :style="{
                    width: `${clampPercent(partition.usagePercent)}%`,
                    background: 'var(--monitor-disk)',
                  }"
                />
              </div>
              <strong class="partition-percent">{{ formatPercent(partition.usagePercent) }}%</strong>
            </div>
          </div>
        </section>
        </el-tab-pane>

        <el-tab-pane v-if="settings.showGpu && gpu" label="显卡" name="gpu">
        <section class="panel tab-panel">
          <header class="panel-head">
            <div>
              <h2>显卡</h2>
              <p>{{ formatGpuName(gpu.name) }}</p>
            </div>
            <span class="panel-badge">NVIDIA</span>
          </header>

          <div class="gpu-main">
            <GaugeRing :value="gpu.usagePercent" :color="gpuColor" :size="78">
              <span class="gauge-value">{{ formatPercent(gpu.usagePercent) }}<small>%</small></span>
            </GaugeRing>
            <div class="gpu-copy">
              <strong>显存 {{ formatGpuMemory(gpu.memoryUsedMb) }}</strong>
              <span>/ {{ formatGpuMemory(gpu.memoryTotalMb) }}</span>
              <div class="mini-bar">
                <span
                  :style="{
                    width: `${vramPercent}%`,
                    background: 'var(--monitor-gpu)',
                  }"
                />
              </div>
            </div>
          </div>

          <div class="stat-grid gpu-stats">
            <div class="stat">
              <span>温度</span>
              <strong>{{ gpu.temperatureC == null ? '—' : `${Math.round(gpu.temperatureC)} °C` }}</strong>
            </div>
            <div class="stat">
              <span>功耗</span>
              <strong>{{ gpu.powerWatts == null ? '—' : `${Math.round(gpu.powerWatts)} W` }}</strong>
              <small v-if="gpu.powerLimitWatts">/ {{ Math.round(gpu.powerLimitWatts) }} W</small>
            </div>
            <div class="stat">
              <span>风扇</span>
              <strong>{{ gpu.fanPercent == null ? '—' : `${Math.round(gpu.fanPercent)}%` }}</strong>
            </div>
            <div class="stat">
              <span>核心频率</span>
              <strong>{{ formatGpuClock(gpu.clockMhz) }}</strong>
            </div>
          </div>
        </section>
        </el-tab-pane>

        <el-tab-pane
          v-if="settings.showTopProcess || showSystemPanel"
          label="进程与系统"
          name="system"
        >
        <div class="system-tab-grid">
        <section v-if="settings.showTopProcess && topProcess" class="panel tab-panel" data-testid="monitor-processes">
          <header class="panel-head">
            <div>
              <h2>进程亮点</h2>
              <p>每 2 秒采样一次</p>
            </div>
            <button class="text-action" type="button" @click="go('/tools/processes')">
              进程监控
            </button>
          </header>

          <div class="process-grid">
            <div class="process-card">
              <div class="process-kind">CPU 最忙</div>
              <template v-if="topProcess.cpu">
                <strong class="process-name" :title="topProcess.cpu.name">{{ topProcess.cpu.name }}</strong>
                <span class="process-meta">PID {{ topProcess.cpu.processId }}</span>
                <div class="process-value">
                  <strong>{{ formatPercent(topProcess.cpu.cpuPercent) }}<small>%</small></strong>
                  <div class="mini-bar">
                    <span
                      :style="{
                        width: `${clampPercent(topProcess.cpu.cpuPercent)}%`,
                        background: 'var(--monitor-cpu)',
                      }"
                    />
                  </div>
                </div>
              </template>
              <span v-else class="process-placeholder">等待第二次采样…</span>
            </div>

            <div class="process-card memory">
              <div class="process-kind">内存最大</div>
              <template v-if="topProcess.memory">
                <strong class="process-name" :title="topProcess.memory.name">{{ topProcess.memory.name }}</strong>
                <span class="process-meta">PID {{ topProcess.memory.processId }}</span>
                <div class="process-value">
                  <strong>{{ formatBytes(topProcess.memory.memoryBytes) }}</strong>
                  <div class="mini-bar">
                    <span
                      :style="{
                        width: `${topMemoryPercent}%`,
                        background: 'var(--monitor-memory)',
                      }"
                    />
                  </div>
                </div>
              </template>
              <span v-else class="process-placeholder">等待采样…</span>
            </div>
          </div>
        </section>

        <section v-if="showSystemPanel && counters && runtime" class="panel">
          <header class="panel-head">
            <div>
              <h2>系统与运行</h2>
              <p>{{ snapshot.hostname }}</p>
            </div>
            <span class="panel-badge">Windows</span>
          </header>

          <div v-if="settings.showCounters" class="system-section">
            <div class="section-label">系统统计</div>
            <div class="counter-grid">
              <div>
                <span>进程</span>
                <strong>{{ formatCount(counters.processCount) }}</strong>
              </div>
              <div>
                <span>线程</span>
                <strong>{{ formatCount(counters.threadCount) }}</strong>
              </div>
              <div>
                <span>句柄</span>
                <strong>{{ formatCount(counters.handleCount) }}</strong>
              </div>
            </div>
          </div>

          <div v-if="settings.showSystemDetail" class="system-section">
            <div class="section-label">系统细节</div>
            <div class="detail-pairs">
              <span>提交内存 <b>{{ formatBytes(memory?.commitUsedBytes) }} / {{ formatBytes(memory?.commitLimitBytes) }}</b></span>
              <span>系统缓存 <b>{{ formatBytes(memory?.cacheBytes) }}</b></span>
              <span>上下文切换 <b>{{ formatRateCount(cpu?.contextSwitchesPerSecond) }}/s</b></span>
              <span>中断 <b>{{ formatRateCount(cpu?.interruptsPerSecond) }}/s</b></span>
            </div>
          </div>

          <div v-if="settings.showRuntime" class="system-section">
            <div class="section-label">运行信息</div>
            <div class="detail-pairs">
              <span>运行时长 <b>{{ formatUptime(runtime.uptimeSeconds) }}</b></span>
              <span>开机时间 <b>{{ formatDateTime(runtime.bootTime) }}</b></span>
              <span v-if="batteryLabel">电池 <b>{{ batteryLabel }}</b></span>
            </div>
          </div>
        </section>
        </div>
        </el-tab-pane>
      </WindowsTabs>

    </template>

    <el-drawer
      v-model="settingsOpen"
      title="监控显示项"
      size="380px"
      append-to-body
    >
      <div class="settings-panel" data-testid="monitor-settings-drawer">
        <p class="settings-tip">选择首页要展示的区块，变更立即生效并写入本机配置。</p>

        <div class="settings-list">
          <div
            v-for="item in settingItems"
            :key="item.key"
            class="settings-item"
            :class="{ disabled: item.key === 'showGpu' && !hasGpu }"
          >
            <div class="settings-copy">
              <strong>{{ item.title }}</strong>
              <span>{{ item.key === 'showGpu' && !hasGpu ? '未检测到 NVIDIA 显卡' : item.description }}</span>
            </div>
            <el-switch
              :model-value="settings[item.key]"
              :disabled="item.key === 'showGpu' && !hasGpu"
              @update:model-value="(value: string | number | boolean) => updateSetting(item.key, Boolean(value))"
            />
          </div>
        </div>

        <div class="settings-divider" />

        <div class="settings-item">
          <div class="settings-copy">
            <strong>刷新频率</strong>
            <span>数值越小越实时，CPU 占用也略高</span>
          </div>
          <el-select
            :model-value="settings.refreshIntervalMs"
            style="width: 108px"
            @update:model-value="onRefreshChange"
          >
            <el-option
              v-for="option in refreshOptions"
              :key="option.value"
              :label="option.label"
              :value="option.value"
            />
          </el-select>
        </div>

        <div class="settings-actions">
          <el-button @click="resetSettings">恢复默认</el-button>
          <el-button type="primary" @click="settingsOpen = false">完成</el-button>
        </div>
        <p class="settings-note">数据由宿主按间隔主动推送，离开首页立即停止推送，不在后台空转。</p>
      </div>
    </el-drawer>
  </section>
</template>

<style scoped>
.monitor-page {
  display: flex;
  flex-direction: column;
  gap: 14px;
  max-width: 1240px;
  margin: 0 auto;
  padding-bottom: 8px;
}

.monitor-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 24px;
  padding: 4px 2px 2px;
}

.monitor-heading {
  min-width: 0;
}

.eyebrow {
  display: flex;
  align-items: center;
  gap: 8px;
  color: var(--text-muted);
  font-size: 11px;
  font-weight: 650;
  letter-spacing: 0.12em;
}

.live-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--text-muted);
}

.live-dot.active {
  background: var(--monitor-ok);
  box-shadow: 0 0 0 4px color-mix(in srgb, var(--monitor-ok) 16%, transparent);
  animation: monitor-pulse 2.2s ease-out infinite;
}

.title-line {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 5px;
}

.title-line h1 {
  margin: 0;
  font-size: 26px;
  font-weight: 680;
  letter-spacing: -0.02em;
}

.host-chip {
  max-width: 240px;
  overflow: hidden;
  padding: 3px 9px;
  border: 1px solid var(--border);
  border-radius: 999px;
  background: var(--surface-alt);
  color: var(--text-secondary);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.monitor-heading p {
  margin: 6px 0 0;
  color: var(--text-secondary);
  font-size: 12px;
}

.header-actions {
  display: flex;
  flex: 0 0 auto;
  align-items: center;
  gap: 8px;
  padding-top: 20px;
}

.updated-chip {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  height: 24px;
  padding: 0 10px;
  border: 1px solid var(--border);
  border-radius: 999px;
  background: var(--surface);
  color: var(--text-muted);
  font-size: 11px;
  white-space: nowrap;
}

.updated-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--monitor-ok);
}

.updated-chip.sampling .updated-dot {
  background: var(--accent);
  animation: monitor-pulse 1s ease-out infinite;
}

.updated-chip.paused .updated-dot {
  background: var(--text-muted);
}

.metric-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 12px;
}

.monitor-tabs {
  min-height: 0;
}

.monitor-tabs :deep(.el-tabs__header) {
  margin-bottom: 12px;
}

.monitor-tabs :deep(.el-tabs__content) {
  overflow: visible;
}

.overview-summary {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
  margin-top: 12px;
}

.summary-tile {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  padding: 10px 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
}

.summary-tile > span {
  color: var(--text-muted);
  font-size: 10px;
}

.summary-tile strong {
  overflow: hidden;
  color: var(--text);
  font-size: 13px;
  font-variant-numeric: tabular-nums;
  font-weight: 640;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.summary-tile small {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.metric-card {
  position: relative;
  display: flex;
  min-width: 0;
  min-height: 170px;
  flex-direction: column;
  gap: 12px;
  overflow: hidden;
  padding: 14px 15px 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background:
    radial-gradient(circle at 100% 0%, var(--monitor-card-glow), transparent 52%),
    var(--surface);
}

.metric-card::before {
  position: absolute;
  inset: 0 0 auto;
  height: 2px;
  background: linear-gradient(90deg, var(--metric-color), transparent 82%);
  content: '';
  opacity: 0.85;
}

.metric-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  color: var(--text-secondary);
  font-size: 12px;
  font-weight: 600;
}

.metric-tag {
  padding: 2px 6px;
  border-radius: 4px;
  background: var(--surface-alt);
  color: var(--text-muted);
  font-family: var(--font-mono);
  font-size: 9px;
  font-weight: 600;
  letter-spacing: 0.06em;
}

.metric-body {
  display: flex;
  align-items: center;
  gap: 13px;
  min-width: 0;
}

.gauge-value {
  color: var(--text);
  font-size: 19px;
  font-variant-numeric: tabular-nums;
  font-weight: 670;
  letter-spacing: -0.03em;
  line-height: 1;
}

.gauge-value small {
  margin-left: 1px;
  color: var(--text-muted);
  font-size: 10px;
  font-weight: 500;
}

.metric-copy {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  color: var(--text-muted);
  font-size: 10px;
  line-height: 1.4;
}

.metric-copy strong {
  overflow: hidden;
  color: var(--text);
  font-size: 15px;
  font-variant-numeric: tabular-nums;
  font-weight: 650;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.metric-copy strong small {
  color: var(--text-muted);
  font-size: 10px;
  font-weight: 500;
}

.mini-io {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 12px;
  margin-top: auto;
  padding-top: 2px;
  color: var(--text-muted);
  font-size: 10px;
  font-variant-numeric: tabular-nums;
}

.network-card {
  gap: 9px;
}

.network-rates {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 10px;
}

.network-rate {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 2px;
}

.network-rate > span {
  color: var(--text-muted);
  font-size: 10px;
}

.network-rate strong {
  overflow: hidden;
  color: var(--text);
  font-size: 17px;
  font-variant-numeric: tabular-nums;
  font-weight: 660;
  letter-spacing: -0.02em;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.network-rate.upload strong {
  color: var(--text-secondary);
}

.network-caption {
  overflow: hidden;
  margin-top: auto;
  color: var(--text-muted);
  font-size: 10px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.panel {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 13px;
  padding: 16px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background: var(--surface);
}

.panel-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}

.panel-head h2 {
  margin: 0;
  font-size: 14px;
  font-weight: 650;
}

.panel-head p {
  overflow: hidden;
  max-width: 360px;
  margin: 3px 0 0;
  color: var(--text-muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.panel-badge {
  flex: 0 0 auto;
  padding: 2px 7px;
  border-radius: 999px;
  background: var(--surface-alt);
  color: var(--text-muted);
  font-size: 10px;
  font-weight: 600;
}

.text-action {
  flex: 0 0 auto;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--accent);
  cursor: pointer;
  font-family: inherit;
  font-size: 11px;
}

.text-action:hover {
  color: var(--accent-hover);
  text-decoration: underline;
}

.cpu-summary {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 8px;
}

.tab-panel {
  animation: monitor-tab-in 160ms ease;
}

.cpu-panel .core-bars {
  height: 148px;
}

.tab-panel .stat-grid {
  grid-template-columns: repeat(4, minmax(0, 1fr));
}

.system-tab-grid {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(320px, 1fr));
  gap: 12px;
  align-items: start;
}

.system-tab-grid .process-grid {
  grid-template-columns: 1fr;
}

.cpu-summary > div {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  padding: 8px 9px;
  border: 1px solid var(--monitor-grid);
  border-radius: 7px;
  background: var(--surface-alt);
}

.cpu-summary span,
.stat span,
.network-stat span,
.io-grid span,
.counter-grid span {
  color: var(--text-muted);
  font-size: 10px;
}

.cpu-summary strong {
  overflow: hidden;
  color: var(--text);
  font-size: 14px;
  font-variant-numeric: tabular-nums;
  font-weight: 640;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.cpu-summary strong small {
  color: var(--text-muted);
  font-size: 9px;
}

.core-block {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding-top: 2px;
}

.core-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  color: var(--text-muted);
  font-size: 10px;
}

.core-bars {
  display: flex;
  align-items: flex-end;
  gap: 3px;
  height: 94px;
  padding: 6px 8px;
  border: 1px solid var(--monitor-grid);
  border-radius: 7px;
  background: var(--surface-alt);
}

.core-bar {
  position: relative;
  display: flex;
  min-width: 2px;
  height: 100%;
  flex: 1 1 0;
  align-items: flex-end;
  border-radius: 2px;
  background: var(--monitor-track);
}

.core-bar > span {
  width: 100%;
  min-height: 0;
  border-radius: 2px;
  background: var(--monitor-cpu);
  transition: height 220ms ease;
}

.core-bar.is-warn > span {
  background: var(--monitor-warn);
}

.core-bar.is-danger > span {
  background: var(--monitor-danger);
}

.core-bar.is-max {
  outline: 1px solid color-mix(in srgb, var(--monitor-cpu) 45%, transparent);
  outline-offset: 1px;
}

.panel-foot {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 14px;
  margin-top: auto;
  color: var(--text-muted);
  font-size: 10px;
  font-variant-numeric: tabular-nums;
}

.usage-bar {
  height: 8px;
  overflow: hidden;
  border-radius: 999px;
  background: var(--monitor-track);
}

.usage-bar > span {
  display: block;
  height: 100%;
  border-radius: inherit;
  transition: width 260ms ease;
}

.usage-caption {
  display: flex;
  align-items: baseline;
  gap: 7px;
  margin-top: -4px;
}

.usage-caption strong {
  color: var(--text);
  font-size: 19px;
  font-variant-numeric: tabular-nums;
  font-weight: 660;
}

.usage-caption span {
  color: var(--text-muted);
  font-size: 10px;
}

.stat-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 9px;
}

.stat {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  padding: 9px 10px;
  border: 1px solid var(--monitor-grid);
  border-radius: 7px;
  background: var(--surface-alt);
}

.stat strong {
  overflow: hidden;
  color: var(--text);
  font-size: 13px;
  font-variant-numeric: tabular-nums;
  font-weight: 630;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.stat small {
  color: var(--text-muted);
  font-size: 9px;
}

.network-stats {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 9px;
}

.network-stat {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  padding: 10px 11px;
  border: 1px solid var(--monitor-grid);
  border-radius: 7px;
  background: var(--surface-alt);
}

.network-stat strong {
  overflow: hidden;
  color: var(--text);
  font-size: 15px;
  font-variant-numeric: tabular-nums;
  font-weight: 650;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.network-stat small {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.network-trend {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 20px;
  padding: 2px 2px 0;
}

.trend-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 5px;
  color: var(--text-muted);
  font-size: 10px;
}

.disk-main,
.gpu-main {
  display: flex;
  align-items: center;
  gap: 16px;
}

.disk-copy,
.gpu-copy {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  flex: 1;
  color: var(--text-muted);
  font-size: 10px;
}

.disk-copy strong,
.gpu-copy strong {
  color: var(--text);
  font-size: 16px;
  font-variant-numeric: tabular-nums;
  font-weight: 650;
}

.disk-copy strong span,
.gpu-copy strong span {
  color: var(--text-muted);
  font-size: 10px;
  font-weight: 500;
}

.gpu-copy .mini-bar,
.process-value .mini-bar {
  margin-top: 4px;
}

.mini-bar {
  height: 5px;
  overflow: hidden;
  border-radius: 999px;
  background: var(--monitor-track);
}

.mini-bar > span {
  display: block;
  height: 100%;
  border-radius: inherit;
  transition: width 260ms ease;
}

.io-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 9px;
}

.io-grid > div {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 2px;
  padding: 9px 10px;
  border: 1px solid var(--monitor-grid);
  border-radius: 7px;
  background: var(--surface-alt);
}

.io-grid strong {
  color: var(--text);
  font-size: 13px;
  font-variant-numeric: tabular-nums;
  font-weight: 630;
}

.io-grid small {
  color: var(--text-muted);
  font-size: 9px;
}

.partition-list {
  display: flex;
  flex-direction: column;
  gap: 7px;
  margin-top: auto;
  padding-top: 2px;
}

.partition-title {
  color: var(--text-muted);
  font-size: 10px;
  font-weight: 600;
}

.partition-row {
  display: grid;
  grid-template-columns: minmax(84px, 1fr) minmax(50px, 1.1fr) 34px;
  align-items: center;
  gap: 9px;
}

.partition-name {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 1px;
}

.partition-name strong {
  color: var(--text);
  font-size: 11px;
  font-weight: 600;
}

.partition-name span {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 9px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.partition-percent {
  color: var(--text-secondary);
  font-size: 10px;
  font-variant-numeric: tabular-nums;
  font-weight: 600;
  text-align: right;
}

.gpu-stats {
  margin-top: 2px;
}

.process-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 10px;
}

.process-card {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 3px;
  padding: 11px;
  border: 1px solid var(--monitor-grid);
  border-radius: 8px;
  background:
    linear-gradient(135deg, color-mix(in srgb, var(--monitor-cpu) 7%, transparent), transparent 60%),
    var(--surface-alt);
}

.process-card.memory {
  background:
    linear-gradient(135deg, color-mix(in srgb, var(--monitor-memory) 7%, transparent), transparent 60%),
    var(--surface-alt);
}

.process-kind {
  color: var(--text-muted);
  font-size: 9px;
  font-weight: 600;
  letter-spacing: 0.04em;
}

.process-name {
  overflow: hidden;
  color: var(--text);
  font-size: 14px;
  font-weight: 650;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.process-meta {
  color: var(--text-muted);
  font-size: 9px;
}

.process-value {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-top: 6px;
}

.process-value > strong {
  flex: 0 0 auto;
  color: var(--text);
  font-size: 13px;
  font-variant-numeric: tabular-nums;
  font-weight: 640;
}

.process-value > strong small {
  color: var(--text-muted);
  font-size: 9px;
}

.process-value .mini-bar {
  flex: 1;
}

.process-placeholder {
  margin-top: 9px;
  color: var(--text-muted);
  font-size: 11px;
}

.system-section {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.section-label {
  color: var(--text-muted);
  font-size: 9px;
  font-weight: 650;
  letter-spacing: 0.06em;
  text-transform: uppercase;
}

.counter-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 8px;
}

.counter-grid > div {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 8px 9px;
  border: 1px solid var(--monitor-grid);
  border-radius: 7px;
  background: var(--surface-alt);
}

.counter-grid strong {
  color: var(--text);
  font-size: 15px;
  font-variant-numeric: tabular-nums;
  font-weight: 650;
}

.detail-pairs {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.detail-pairs > span {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 12px;
  color: var(--text-muted);
  font-size: 10px;
}

.detail-pairs b {
  overflow: hidden;
  color: var(--text-secondary);
  font-size: 10px;
  font-variant-numeric: tabular-nums;
  font-weight: 600;
  text-align: right;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.monitor-empty {
  padding: 48px 20px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background: var(--surface);
}

.settings-panel {
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.settings-tip,
.settings-note {
  margin: 0;
  color: var(--text-muted);
  font-size: 11px;
  line-height: 1.6;
}

.settings-list {
  display: flex;
  flex-direction: column;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  overflow: hidden;
}

.settings-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 14px;
  padding: 10px 12px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
}

.settings-item:last-child {
  border-bottom: 0;
}

.settings-list .settings-item:last-child {
  border-bottom: 0;
}

.settings-item.disabled {
  opacity: 0.55;
}

.settings-copy {
  display: flex;
  min-width: 0;
  flex-direction: column;
  gap: 2px;
}

.settings-copy strong {
  color: var(--text);
  font-size: 12px;
  font-weight: 600;
}

.settings-copy span {
  color: var(--text-muted);
  font-size: 10px;
  line-height: 1.4;
}

.settings-divider {
  height: 1px;
  background: var(--border);
}

.settings-actions {
  display: flex;
  justify-content: flex-end;
  gap: 8px;
  padding-top: 2px;
}

@keyframes monitor-pulse {
  0% {
    box-shadow: 0 0 0 0 color-mix(in srgb, var(--monitor-ok) 28%, transparent);
  }
  70% {
    box-shadow: 0 0 0 6px transparent;
  }
  100% {
    box-shadow: 0 0 0 0 transparent;
  }
}

@keyframes monitor-tab-in {
  from {
    opacity: 0;
    transform: translateY(3px);
  }
  to {
    opacity: 1;
    transform: translateY(0);
  }
}

@media (max-width: 900px) {
  .metric-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 760px) {
  .monitor-header {
    flex-direction: column;
    gap: 10px;
  }

  .header-actions {
    flex-wrap: wrap;
    padding-top: 0;
  }

  .network-stats,
  .network-trend,
  .cpu-summary,
  .overview-summary {
    grid-template-columns: 1fr 1fr;
  }

  .tab-panel .stat-grid {
    grid-template-columns: 1fr 1fr;
  }
}

@media (max-width: 520px) {
  .metric-grid {
    grid-template-columns: 1fr;
  }

  .process-grid,
  .stat-grid,
  .network-stats,
  .network-trend,
  .io-grid,
  .cpu-summary,
  .overview-summary,
  .tab-panel .stat-grid {
    grid-template-columns: 1fr;
  }
}
</style>
