<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { PreviewData, PreviewEntry } from '@/bridge/contracts'
import OfficePreview from '@/components/preview/OfficePreview.vue'
import FileTreeNode from '@/components/preview/FileTreeNode.vue'
import { TreeEntryLimit, type PreviewTreeNode } from '@/components/preview/tree'

const route = useRoute()
const router = useRouter()
const queue = ref<string[]>([])
const index = ref(0)
const data = ref<PreviewData | null>(null)
const loading = ref(false)
const error = ref('')
const showRendered = ref(false)
const showMarkdownRendered = ref(false)
const markdownHtml = ref('')
const editing = ref(false)
const editText = ref('')
const saving = ref(false)
const hexEditing = ref(false)
const hexDraft = ref('')
const smallMode = ref(false)
const maximized = ref(false)
const imageScale = ref(1)
const imageX = ref(0)
const imageY = ref(0)
const imageRotation = ref(0)
const naturalSize = ref(false)
const viewerRef = ref<HTMLElement | null>(null)
const audioRef = ref<HTMLAudioElement | null>(null)
const videoRef = ref<HTMLVideoElement | null>(null)
const audioPlaying = ref(false)
const audioPosition = ref(0)
const audioDuration = ref(0)
const audioVolume = ref(100)
interface LyricLine { time: number; text: string }
const lyrics = ref<LyricLine[]>([])
const imageDragging = ref(false)
const folderHistory = ref<string[]>([])
const folderIndex = ref(-1)
const folderRoot = ref('')
const folderName = ref('')
const folderParent = ref('')
const treeRoot = ref<PreviewTreeNode | null>(null)
const selectedPath = ref('')
const selectedLoading = ref(false)
let previewLoadToken = 0
const dragStart = { x: 0, y: 0, imageX: 0, imageY: 0 }
const unsubscribers: Array<() => void> = []

const currentPath = computed(() => queue.value[index.value] ?? '')
const kind = computed(() => data.value?.kind ?? '')
const isFolder = computed(() => kind.value === 'folder' || kind.value === 'Archive')
const isImage = computed(() => kind.value === 'Image' || kind.value === 'Svg')
const isAudio = computed(() => kind.value === 'Audio')
const isVideo = computed(() => kind.value === 'Video')
const isPdf = computed(() => kind.value === 'Pdf')
const isFont = computed(() => kind.value === 'Font')
const isText = computed(() => ['Text', 'Code', 'Markdown', 'WebPage', 'Csv'].includes(kind.value))
const isCsv = computed(() => kind.value === 'Csv')
const isBinary = computed(() => kind.value === 'Binary')
const isDocument = computed(() => kind.value === 'Document')
const officeType = computed<'docx' | 'excel' | 'pptx' | ''>(() => {
  const extension = (data.value?.name ?? '').toLowerCase().split('.').pop() ?? ''
  if (extension === 'docx' || extension === 'docm') return 'docx'
  if (extension === 'xlsx' || extension === 'xlsm' || extension === 'xls') return 'excel'
  if (extension === 'pptx' || extension === 'pptm') return 'pptx'
  return ''
})
const canPrev = computed(() => index.value > 0)
const canNext = computed(() => index.value < queue.value.length - 1)
const canEdit = computed(() => ['Text', 'Code', 'Markdown', 'Csv'].includes(kind.value))
const canFolderBack = computed(() => folderIndex.value > 0)
const canFolderForward = computed(
  () => folderIndex.value >= 0 && folderIndex.value < folderHistory.value.length - 1,
)
const entries = computed(() => data.value?.entries ?? [])

const kindLabel = computed(() => {
  const map: Record<string, string> = {
    Text: '文本', Code: '代码', Markdown: 'Markdown', WebPage: '网页', Csv: '表格',
    Image: '图片', Svg: 'SVG', Audio: '音频', Video: '视频', Pdf: 'PDF',
    Font: '字体', Archive: '压缩包', Binary: '二进制', Document: '文档',
    folder: '文件夹', Unknown: '未知',
  }
  return map[kind.value] ?? kind.value
})

const csvRows = computed(() => parseCsv(data.value?.text ?? ''))
const treeNodes = computed(() => treeRoot.value?.children ?? [])
const audioTitle = computed(() => (data.value?.name ?? '').replace(/\.[^.]+$/, ''))
const lyricIndex = computed(() => {
  let found = -1
  for (let i = 0; i < lyrics.value.length; i++) {
    if (lyrics.value[i].time <= audioPosition.value * 1000) found = i
    else break
  }
  return found
})

const headerTitle = computed(() => {
  if (folderRoot.value && data.value && data.value.kind !== 'folder')
    return data.value.name
  return data.value?.name || folderName.value || '文件预览'
})

const headerMeta = computed(() => {
  if (folderRoot.value) {
    if (data.value && data.value.kind !== 'folder')
      return `${kindLabel.value} · ${data.value.sizeText} · ${data.value.path}`
    return folderRoot.value
  }
  return data.value ? `${kindLabel.value} · ${data.value.sizeText} · ${data.value.path}` : ''
})

function toTreeNode(entry: PreviewEntry): PreviewTreeNode {
  return {
    name: entry.name,
    fullPath: entry.fullPath,
    isDirectory: entry.isDirectory,
    kind: entry.kind,
    kindText: entry.kindText,
    sizeText: entry.sizeText,
    expanded: false,
    loading: false,
    children: null,
  }
}

/** 文件夹在前、名称自然排序；单目录超过上限时截断，避免大目录卡住界面。 */
function mapTreeEntries(entries: PreviewEntry[] | null | undefined): PreviewTreeNode[] {
  if (!entries?.length) return []
  return entries
    .slice()
    .sort((left, right) => {
      if (left.isDirectory !== right.isDirectory)
        return left.isDirectory ? -1 : 1
      return left.name.localeCompare(right.name, 'zh-CN', { numeric: true, sensitivity: 'base' })
    })
    .slice(0, TreeEntryLimit)
    .map(toTreeNode)
}

function resetTree() {
  folderRoot.value = ''
  folderName.value = ''
  folderParent.value = ''
  treeRoot.value = null
  selectedPath.value = ''
  selectedLoading.value = false
}

function enterFolderTree(folder: PreviewData) {
  folderRoot.value = folder.path
  folderName.value = folder.name || folder.path
  folderParent.value = folder.directory
  selectedPath.value = ''
  treeRoot.value = {
    name: folder.name,
    fullPath: folder.path,
    isDirectory: true,
    kind: 'folder',
    kindText: '文件夹',
    sizeText: '',
    expanded: true,
    loading: false,
    children: mapTreeEntries(folder.entries),
    truncated: (folder.entries?.length ?? 0) > TreeEntryLimit,
  }
}

function resetContentView() {
  showRendered.value = false
  showMarkdownRendered.value = false
  markdownHtml.value = ''
  editing.value = false
  hexEditing.value = false
  hexDraft.value = ''
  resetImageTransform()
}

async function load(path: string | undefined) {
  if (!path) return
  const token = ++previewLoadToken
  loading.value = true
  error.value = ''
  resetTree()
  resetContentView()
  try {
    const result = await rpc.invoke('preview.load', { path })
    if (token !== previewLoadToken)
      return
    data.value = result
    if (!result.ok)
      error.value = result.error ?? '加载失败'
    if (result.kind === 'folder') {
      enterFolderTree(result)
      if (folderHistory.value.length === 0) {
        folderHistory.value = [path]
        folderIndex.value = 0
      }
    }
  } catch (exception) {
    if (token === previewLoadToken)
      error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    if (token === previewLoadToken)
      loading.value = false
  }
}

/** 展开 / 折叠文件树目录，子项按需读取。 */
async function toggleTreeNode(node: PreviewTreeNode) {
  if (!node.isDirectory) {
    await selectTreeFile(node)
    return
  }
  if (node.expanded) {
    node.expanded = false
    return
  }
  node.expanded = true
  if (node.children)
    return

  node.loading = true
  try {
    const result = await rpc.invoke('preview.load', { path: node.fullPath })
    if (!result.ok) {
      node.expanded = false
      ElMessage.warning(result.error ?? `无法读取 ${node.name}`)
      return
    }
    node.children = mapTreeEntries(result.entries)
    node.truncated = (result.entries?.length ?? 0) > TreeEntryLimit
  } catch (exception) {
    node.expanded = false
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    node.loading = false
  }
}

/** 点击文件树里的文件：右侧显示详情，不改变外层预览队列。 */
async function selectTreeFile(node: PreviewTreeNode) {
  const token = ++previewLoadToken
  selectedPath.value = node.fullPath
  selectedLoading.value = true
  error.value = ''
  resetContentView()
  try {
    const result = await rpc.invoke('preview.load', { path: node.fullPath })
    if (token !== previewLoadToken)
      return
    data.value = result
    if (!result.ok)
      error.value = result.error ?? '加载失败'
  } catch (exception) {
    if (token === previewLoadToken)
      error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    if (token === previewLoadToken)
      selectedLoading.value = false
  }
}

async function refreshTree() {
  if (folderRoot.value)
    await load(folderRoot.value)
}

async function openParentFolder() {
  if (folderParent.value)
    await openFolder(folderParent.value)
}

async function openFolderInExplorer() {
  if (!folderRoot.value)
    return
  try {
    const result = await rpc.invoke('shell.openFolder', { path: folderRoot.value })
    if (!result.ok)
      ElMessage.warning(result.message)
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

async function openFolder(path: string, record = true) {
  if (!path) return
  if (record) {
    folderHistory.value = folderHistory.value.slice(0, folderIndex.value + 1)
    folderHistory.value.push(path)
    folderIndex.value = folderHistory.value.length - 1
  }
  await load(path)
}

async function goFolder(delta: number) {
  const next = folderIndex.value + delta
  if (next < 0 || next >= folderHistory.value.length) return
  folderIndex.value = next
  await load(folderHistory.value[next])
}

function go(delta: number) {
  const next = index.value + delta
  if (next < 0 || next >= queue.value.length) return
  index.value = next
  void load(queue.value[next])
}

async function close() {
  try {
    await rpc.invoke('preview.close')
  } catch {
    // 由 preview.closed 事件负责返回
  }
}

/** 关闭预览并返回上一页；宿主不可用时直接在 SPA 内回退。 */
async function backPrevious() {
  try {
    await rpc.invoke('preview.close')
  } catch {
    goBack()
  }
}

async function toggleSmall() {
  try {
    const result = await rpc.invoke('preview.toggleSmall')
    smallMode.value = result.small
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

function minimizeWindow() {
  void rpc.invoke('window.minimize').catch(() => {})
}

async function toggleMaximizeWindow() {
  try {
    const result = await rpc.invoke('window.toggleMaximize')
    maximized.value = result.maximized
  } catch {
    // 宿主未就绪时忽略
  }
}

/** 标题栏拖拽交给宿主走系统移动循环，支持贴边与最大化还原。 */
const windowDrag = { armed: false, startX: 0, startY: 0 }

function startWindowDrag(event: PointerEvent) {
  if (event.button !== 0) return
  const target = event.target as HTMLElement | null
  if (target?.closest('button, a, input, textarea, select')) return
  windowDrag.armed = true
  windowDrag.startX = event.clientX
  windowDrag.startY = event.clientY
  window.addEventListener('pointermove', onWindowDragMove)
  window.addEventListener('pointerup', endWindowDrag)
  window.addEventListener('pointercancel', endWindowDrag)
}

/** 手指/鼠标确实拖动后才进入系统移动循环，避免单纯点击标题栏时卡在拖动态。 */
function onWindowDragMove(event: PointerEvent) {
  if (!windowDrag.armed) return
  if (Math.abs(event.clientX - windowDrag.startX) < 4
    && Math.abs(event.clientY - windowDrag.startY) < 4)
    return
  endWindowDrag()
  void rpc.invoke('window.drag').catch(() => {})
}

function endWindowDrag() {
  windowDrag.armed = false
  window.removeEventListener('pointermove', onWindowDragMove)
  window.removeEventListener('pointerup', endWindowDrag)
  window.removeEventListener('pointercancel', endWindowDrag)
}

function goBack() {
  if (route.path !== '/preview') return
  if (window.history.length > 1) router.back()
  else void router.push('/')
}

async function openEntry(entry: { fullPath: string; isDirectory: boolean }) {
  if (entry.isDirectory || !entry.fullPath) {
    if (entry.isDirectory)
      await openFolder(entry.fullPath)
    return
  }
  queue.value = [entry.fullPath]
  index.value = 0
  await load(entry.fullPath)
}

function startEdit() {
  if (!data.value) return
  editText.value = data.value.text ?? ''
  showMarkdownRendered.value = false
  editing.value = true
}

function cancelEdit() {
  editing.value = false
  editText.value = ''
}

async function saveText() {
  if (!data.value?.path || saving.value) return
  saving.value = true
  try {
    const result = await rpc.invoke('preview.saveText', {
      path: data.value.path,
      text: editText.value,
    })
    if (!result.ok) {
      ElMessage.error(result.error ?? '保存失败')
      return
    }
    data.value = { ...data.value, text: editText.value, size: result.size ?? data.value.size }
    editing.value = false
    ElMessage.success('已保存')
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    saving.value = false
  }
}

function startHexEdit() {
  if (!data.value || data.value.truncated)
    return
  hexDraft.value = data.value.hex ?? ''
  hexEditing.value = true
}

async function saveHex() {
  if (!data.value?.path || saving.value) return
  saving.value = true
  try {
    const result = await rpc.invoke('preview.saveHex', {
      path: data.value.path,
      hex: hexDraft.value,
    })
    if (!result.ok) {
      ElMessage.error(result.error ?? '保存失败')
      return
    }
    hexEditing.value = false
    ElMessage.success('已保存')
    await load(data.value.path)
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    saving.value = false
  }
}

function resetImageTransform() {
  imageScale.value = 1
  imageX.value = 0
  imageY.value = 0
  imageRotation.value = 0
  naturalSize.value = false
}

function zoomImage(factor: number) {
  imageScale.value = Math.min(8, Math.max(0.1, imageScale.value * factor))
}

/** 以实际像素显示图片（1:1）。 */
function showNaturalSize() {
  naturalSize.value = true
  imageScale.value = 1
  imageX.value = 0
  imageY.value = 0
}

/** 双击图片在「适应窗口」与「实际大小」之间切换。 */
function onImageDblClick() {
  if (naturalSize.value && imageScale.value === 1) resetImageTransform()
  else showNaturalSize()
}

function rotateImage(degrees: number) {
  imageRotation.value = (imageRotation.value + degrees + 360) % 360
}

/** 图片视图全屏（Esc 退出）。 */
async function toggleViewerFullscreen() {
  const element = viewerRef.value
  if (!element) return
  try {
    if (document.fullscreenElement) await document.exitFullscreen()
    else await element.requestFullscreen()
  } catch {
    // 浏览器拒绝全屏时忽略
  }
}

function formatMediaTime(seconds: number) {
  if (!Number.isFinite(seconds) || seconds < 0) seconds = 0
  const total = Math.floor(seconds)
  return `${String(Math.floor(total / 60)).padStart(2, '0')}:${String(total % 60).padStart(2, '0')}`
}

function toggleAudioPlay() {
  const audio = audioRef.value
  if (!audio) return
  if (audio.paused) void audio.play().catch(() => { audioPlaying.value = false })
  else audio.pause()
}

function onAudioSeek(event: Event) {
  const value = Number((event.target as HTMLInputElement).value)
  audioPosition.value = value
  if (audioRef.value && audioDuration.value > 0) audioRef.value.currentTime = value
}

function onAudioVolume(event: Event) {
  audioVolume.value = Number((event.target as HTMLInputElement).value)
  if (audioRef.value) audioRef.value.volume = audioVolume.value / 100
}

/** 点击歌词行跳转播放位置。 */
function seekAudio(milliseconds: number) {
  if (audioRef.value) audioRef.value.currentTime = milliseconds / 1000
}

function parseLrc(content: string): LyricLine[] {
  const lines: LyricLine[] = []
  for (const raw of content.split(/\r?\n/)) {
    const matches = [...raw.matchAll(/\[(\d{1,2}):(\d{2})(?:[.:](\d{1,3}))?\]/g)]
    if (matches.length === 0) continue
    const text = raw.replace(/\[[^\]]*\]/g, '').trim()
    if (!text) continue
    for (const match of matches) {
      const minutes = Number(match[1])
      const seconds = Number(match[2])
      const fraction = match[3] ? Number(match[3].padEnd(3, '0')) : 0
      lines.push({ time: minutes * 60000 + seconds * 1000 + fraction, text })
    }
  }
  lines.sort((a, b) => a.time - b.time)
  return lines
}

/** 读取音频同目录的同名 .lrc 歌词。 */
async function loadLyrics(audioPath: string) {
  lyrics.value = []
  const lrcPath = audioPath.replace(/\.[^.\\/]+$/, '.lrc')
  try {
    const result = await rpc.invoke('text.read', { path: lrcPath })
    if (result.ok) lyrics.value = parseLrc(result.text)
  } catch {
    // 没有歌词文件时静默
  }
}

/** 音频地址变化时重置进度并自动播放；视频只重置播放状态。 */
watch(
  () => data.value?.fileUrl,
  async (url) => {
    if (!url) return
    if (isAudio.value) {
      audioPosition.value = 0
      audioDuration.value = 0
      void loadLyrics(data.value?.path ?? '')
      await nextTick()
      const audio = audioRef.value
      if (audio) {
        audio.volume = audioVolume.value / 100
        try {
          await audio.play()
        } catch {
          // 自动播放被拦截时等待用户点击
        }
      }
    } else if (isVideo.value) {
      // 视频切到下一个文件时依赖原生控件重新开始
    }
  },
)

function onAudioTimeUpdate() {
  const audio = audioRef.value
  if (audio) audioPosition.value = audio.currentTime
}

function onAudioLoadedMetadata() {
  if (audioRef.value) audioDuration.value = audioRef.value.duration || 0
}

/** 播完自动切到队列里的下一个文件。 */
function onAudioEnded() {
  audioPlaying.value = false
  if (canNext.value) go(1)
}

function toggleVideoPlay() {
  const video = videoRef.value
  if (!video) return
  if (video.paused) void video.play()
  else video.pause()
}

/** 视频双击 / 按钮全屏。 */
async function toggleVideoFullscreen() {
  const video = videoRef.value
  if (!video) return
  try {
    if (document.fullscreenElement) await document.exitFullscreen()
    else await video.requestFullscreen()
  } catch {
    // 忽略全屏失败
  }
}

function onImageWheel(event: WheelEvent) {
  zoomImage(event.deltaY < 0 ? 1.15 : 1 / 1.15)
}

function onImagePointerDown(event: PointerEvent) {
  const target = event.currentTarget as HTMLElement
  target.setPointerCapture(event.pointerId)
  imageDragging.value = true
  dragStart.x = event.clientX
  dragStart.y = event.clientY
  dragStart.imageX = imageX.value
  dragStart.imageY = imageY.value
}

function onImagePointerMove(event: PointerEvent) {
  if (!imageDragging.value) return
  imageX.value = dragStart.imageX + (event.clientX - dragStart.x)
  imageY.value = dragStart.imageY + (event.clientY - dragStart.y)
}

function onImagePointerUp(event: PointerEvent) {
  imageDragging.value = false
  const target = event.currentTarget as HTMLElement
  if (target.hasPointerCapture(event.pointerId))
    target.releasePointerCapture(event.pointerId)
}

async function openLegacy() {
  if (!data.value?.path) return
  try {
    const result = await rpc.invoke('preview.openLegacy', { path: data.value.path })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

async function toggleMarkdown() {
  if (showMarkdownRendered.value) {
    showMarkdownRendered.value = false
    return
  }
  if (!data.value?.path) return
  try {
    const result = await rpc.invoke('preview.markdown', { path: data.value.path })
    if (!result.ok) {
      ElMessage.warning(result.error ?? 'Markdown 渲染失败')
      return
    }
    markdownHtml.value = result.html ?? ''
    showMarkdownRendered.value = true
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

function onKeydown(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null
  if (editing.value || hexEditing.value) {
    if (event.key === 'Escape') {
      event.stopPropagation()
      if (editing.value) cancelEdit()
      else hexEditing.value = false
    }
    return
  }
  if (target && ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))
    return
  if (event.key === 'Escape') {
    void close()
    return
  }
  if (event.key === 'ArrowLeft') go(-1)
  if (event.key === 'ArrowRight') go(1)
  if (event.key === ' ' && (isAudio.value || isVideo.value)) {
    event.preventDefault()
    if (isAudio.value) toggleAudioPlay()
    else toggleVideoPlay()
  }
}

function parseCsv(text: string): string[][] {
  if (!text) return []
  const delimiter = text.includes('\t') && !text.includes(',') ? '\t' : ','
  const rows: string[][] = []
  let row: string[] = []
  let field = ''
  let quoted = false

  for (let i = 0; i < text.length && rows.length < 500; i++) {
    const char = text[i]
    if (quoted) {
      if (char === '"') {
        if (text[i + 1] === '"') {
          field += '"'
          i++
        } else {
          quoted = false
        }
      } else {
        field += char
      }
      continue
    }

    if (char === '"') {
      quoted = true
    } else if (char === delimiter) {
      row.push(field)
      field = ''
      if (row.length >= 80) break
    } else if (char === '\n') {
      row.push(field)
      rows.push(row)
      row = []
      field = ''
    } else if (char !== '\r') {
      field += char
    }
  }

  if (field.length > 0 || row.length > 0) {
    row.push(field)
    rows.push(row)
  }
  return rows
}

onMounted(async () => {
  unsubscribers.push(
    rpc.on('preview.open', (payload) => {
      queue.value = payload.paths
      index.value = 0
      folderHistory.value = []
      folderIndex.value = -1
      smallMode.value = false
      maximized.value = false
      void load(payload.paths[0])
    }),
    rpc.on('preview.closed', () => {
      goBack()
    }),
    rpc.on('window.stateChanged', (payload) => {
      maximized.value = payload.maximized
    }),
  )

  try {
    const state = await rpc.invoke('window.state')
    maximized.value = state.maximized
  } catch {
    // 旧宿主没有该方法时按还原状态处理
  }

  try {
    const current = await rpc.invoke('preview.current')
    if (current.paths.length > 0) {
      queue.value = current.paths
      index.value = 0
      folderHistory.value = []
      folderIndex.value = -1
      await load(current.paths[0])
    } else if (typeof route.query.path === 'string') {
      queue.value = [route.query.path]
      folderHistory.value = []
      folderIndex.value = -1
      await load(route.query.path)
    }
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  }

  window.addEventListener('keydown', onKeydown)
})

onBeforeUnmount(() => {
  endWindowDrag()
  for (const unsubscribe of unsubscribers)
    unsubscribe()
  window.removeEventListener('keydown', onKeydown)
})
</script>

<template>
  <section class="preview-page" data-testid="preview-page">
    <header
      class="preview-header"
      data-testid="preview-titlebar"
      @pointerdown="startWindowDrag"
      @dblclick="toggleMaximizeWindow"
    >
      <div class="preview-title">
        <strong>{{ headerTitle }}</strong>
        <span v-if="headerMeta" class="preview-meta">{{ headerMeta }}</span>
      </div>
      <div class="preview-actions" @pointerdown.stop @dblclick.stop>
        <button
          class="preview-back"
          type="button"
          title="返回上一页"
          aria-label="返回上一页"
          data-testid="preview-back"
          @click="backPrevious"
        >
          <svg viewBox="0 0 1024 1024" aria-hidden="true">
            <path
              d="M947.4 864C893.2 697.7 736.2 578.9 551 575.5c-23.1-0.4-44.9 0.1-65.6 1.5v164.3c0.1 0.5 0.2 1 0.2 1.5 0 4-3.3 7.3-7.3 7.3-2.7 0-5-1.4-6.2-3.5v0.7L68.8 465.4h2.1c-4 0-7.3-3.3-7.3-7.3 0-2.9 1.7-5.4 4.1-6.6L472 169v0.7c1.3-2.1 3.6-3.5 6.2-3.5 4 0 7.3 3.3 7.3 7.3 0 0.5-0.1 1-0.2 1.5v159.4c18.5-0.9 37.9-1.2 58.3-0.8 230.1 3.9 416.7 196.9 416.7 427.1 0.1 35.5-4.5 70.2-12.9 103.3z m-462-704.4v0.2h-0.4l0.4-0.2z m0 596.9l-0.3-0.2h0.3v0.2z"
            />
          </svg>
        </button>
        <el-button size="small" text :disabled="!canPrev" @click="go(-1)">← 上一个</el-button>
        <el-button size="small" text :disabled="!canNext" @click="go(1)">下一个 →</el-button>
        <el-button size="small" text @click="toggleSmall">{{ smallMode ? '还原' : '小窗' }}</el-button>
        <el-button size="small" text @click="openLegacy">旧预览窗</el-button>
        <span class="window-controls" data-testid="preview-window-controls">
          <button type="button" class="window-control" title="最小化" aria-label="最小化" @click="minimizeWindow">
            <svg viewBox="0 0 10 10" aria-hidden="true"><path d="M2 5h6" /></svg>
          </button>
          <button
            type="button"
            class="window-control"
            :title="maximized ? '还原' : '最大化'"
            :aria-label="maximized ? '还原' : '最大化'"
            @click="toggleMaximizeWindow"
          >
            <svg v-if="maximized" viewBox="0 0 10 10" aria-hidden="true">
              <rect x="1.5" y="3" width="5" height="5" />
              <path d="M4 3V1.5h4.5V6H8" />
            </svg>
            <svg v-else viewBox="0 0 10 10" aria-hidden="true">
              <rect x="2" y="2" width="6" height="6" />
            </svg>
          </button>
          <button type="button" class="window-control window-control--close" title="关闭预览" aria-label="关闭预览" @click="close">
            <svg viewBox="0 0 10 10" aria-hidden="true"><path d="M2.5 2.5l5 5M7.5 2.5l-5 5" /></svg>
          </button>
        </span>
      </div>
    </header>

    <el-alert v-if="error" type="error" :title="error" show-icon :closable="false" class="preview-alert" />
    <el-alert v-if="data?.notice" type="warning" :title="data.notice" show-icon :closable="false" class="preview-alert" />

    <div v-loading="loading" class="preview-body" :class="{ 'preview-body--split': folderRoot }">
      <aside v-if="folderRoot" class="folder-tree-pane" data-testid="preview-file-tree">
        <div class="folder-tree-header">
          <span class="folder-tree-title" :title="folderRoot">{{ folderName }}</span>
          <div class="folder-tree-actions">
            <el-button size="small" text :disabled="!folderParent" @click="openParentFolder">上级</el-button>
            <el-button size="small" text @click="refreshTree">刷新</el-button>
            <el-button size="small" text @click="openFolderInExplorer">资源管理器</el-button>
          </div>
        </div>
        <el-scrollbar class="folder-tree-scroll">
          <ul v-if="treeNodes.length" class="folder-tree">
            <FileTreeNode
              v-for="node in treeNodes"
              :key="node.fullPath"
              :node="node"
              :depth="0"
              :selected-path="selectedPath"
              @toggle="toggleTreeNode"
              @select="selectTreeFile"
            />
          </ul>
          <div v-else class="folder-tree-empty">空文件夹</div>
          <div v-if="treeRoot?.truncated" class="folder-tree-note">仅显示前 500 项</div>
        </el-scrollbar>
      </aside>

      <div v-loading="selectedLoading" class="preview-detail" data-testid="preview-detail">
        <template v-if="data">
          <div v-if="isImage" ref="viewerRef" class="image-view" @wheel.prevent="onImageWheel">
          <img
            v-if="data.fileUrl"
            :src="data.fileUrl"
            :alt="data.name"
            :class="{ dragging: imageDragging, natural: naturalSize }"
            :style="{ transform: `translate(${imageX}px, ${imageY}px) scale(${imageScale}) rotate(${imageRotation}deg)` }"
            draggable="false"
            title="双击切换实际大小 / 适应窗口"
            @pointerdown="onImagePointerDown"
            @pointermove="onImagePointerMove"
            @pointerup="onImagePointerUp"
            @pointercancel="onImagePointerUp"
            @dblclick="onImageDblClick"
          />
          <div class="image-tools" data-testid="preview-image-tools" @pointerdown.stop @dblclick.stop>
            <button type="button" class="image-tool" title="缩小" aria-label="缩小" @click="zoomImage(1 / 1.15)">
              <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 6h7" /></svg>
            </button>
            <span class="image-zoom">{{ Math.round(imageScale * 100) }}%</span>
            <button type="button" class="image-tool" title="放大" aria-label="放大" @click="zoomImage(1.15)">
              <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M6 2.5v7M2.5 6h7" /></svg>
            </button>
            <span class="image-tool-divider" />
            <button type="button" class="image-tool" :class="{ on: !naturalSize }" title="适应窗口" @click="resetImageTransform">适应</button>
            <button type="button" class="image-tool" :class="{ on: naturalSize }" title="实际大小 (1:1)" @click="showNaturalSize">1:1</button>
            <span class="image-tool-divider" />
            <button type="button" class="image-tool" title="左旋 90°" aria-label="左旋 90°" @click="rotateImage(-90)">
              <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 4.5A4 4 0 1 1 2 7M2.5 4.5V2M2.5 4.5H5" /></svg>
            </button>
            <button type="button" class="image-tool" title="右旋 90°" aria-label="右旋 90°" @click="rotateImage(90)">
              <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M9.5 4.5A4 4 0 1 0 10 7M9.5 4.5V2M9.5 4.5H7" /></svg>
            </button>
            <span class="image-tool-divider" />
            <button type="button" class="image-tool" title="全屏" aria-label="全屏" @click="toggleViewerFullscreen">
              <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2 4.5V2h2.5M10 4.5V2H7.5M2 7.5V10h2.5M10 7.5V10H7.5" /></svg>
            </button>
          </div>
        </div>

        <div v-else-if="isAudio" class="media-view audio-view" data-testid="preview-audio-player">
          <div class="audio-card">
            <div class="audio-cover" :class="{ spinning: audioPlaying }">♪</div>
            <div class="audio-info">
              <strong class="audio-title">{{ audioTitle || '音频' }}</strong>
              <span class="audio-path preview-meta">{{ data.path }}</span>
              <div class="audio-controls">
                <button type="button" class="audio-btn" :disabled="!canPrev" title="上一个" aria-label="上一个" @click="go(-1)">
                  <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M9.5 2.5v7L4.5 6zM3 2.5v7" /></svg>
                </button>
                <button
                  type="button"
                  class="audio-btn audio-btn--play"
                  :title="audioPlaying ? '暂停（空格）' : '播放（空格）'"
                  :aria-label="audioPlaying ? '暂停' : '播放'"
                  @click="toggleAudioPlay"
                >
                  <svg v-if="audioPlaying" viewBox="0 0 12 12" aria-hidden="true"><path d="M3.5 2.5v7M8.5 2.5v7" /></svg>
                  <svg v-else viewBox="0 0 12 12" aria-hidden="true"><path d="M3.5 2.5l6 3.5-6 3.5z" /></svg>
                </button>
                <button type="button" class="audio-btn" :disabled="!canNext" title="下一个" aria-label="下一个" @click="go(1)">
                  <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 2.5v7l5-3.5zM9 2.5v7" /></svg>
                </button>
                <span class="audio-time">{{ formatMediaTime(audioPosition) }}</span>
                <input
                  class="audio-seek"
                  type="range"
                  min="0"
                  :max="audioDuration || 1"
                  step="0.1"
                  :value="audioPosition"
                  :disabled="!audioDuration"
                  aria-label="播放进度"
                  @input="onAudioSeek"
                />
                <span class="audio-time">{{ formatMediaTime(audioDuration) }}</span>
                <span class="audio-volume-label">音量</span>
                <input
                  class="audio-volume"
                  type="range"
                  min="0"
                  max="100"
                  step="1"
                  :value="audioVolume"
                  aria-label="音量"
                  @input="onAudioVolume"
                />
              </div>
            </div>
          </div>
          <ul v-if="lyrics.length" class="audio-lyrics">
            <li
              v-for="(line, i) in lyrics"
              :key="i"
              :class="{ active: i === lyricIndex }"
              @click="seekAudio(line.time)"
            >
              {{ line.text }}
            </li>
          </ul>
          <audio
            v-if="data.fileUrl"
            ref="audioRef"
            :src="data.fileUrl"
            class="audio-engine"
            @timeupdate="onAudioTimeUpdate"
            @loadedmetadata="onAudioLoadedMetadata"
            @durationchange="onAudioLoadedMetadata"
            @play="audioPlaying = true"
            @pause="audioPlaying = false"
            @ended="onAudioEnded"
          />
        </div>

        <div v-else-if="isVideo" class="media-view video-view">
          <video
            v-if="data.fileUrl"
            ref="videoRef"
            :src="data.fileUrl"
            controls
            @dblclick="toggleVideoFullscreen"
          />
          <button type="button" class="video-fullscreen" title="全屏（双击画面）" aria-label="全屏" @click="toggleVideoFullscreen">
            <svg viewBox="0 0 12 12" aria-hidden="true"><path d="M2 4.5V2h2.5M10 4.5V2H7.5M2 7.5V10h2.5M10 7.5V10H7.5" /></svg>
          </button>
        </div>

        <iframe v-else-if="isPdf && data.fileUrl" :src="data.fileUrl" class="pdf-view" title="PDF 预览" />

        <div v-else-if="isFont" class="font-view">
          <component :is="'style'">{{ `@font-face { font-family: 'PreviewFont'; src: url('${data.fileUrl}'); }` }}</component>
          <div class="font-sample" :style="{ fontFamily: 'PreviewFont' }">
            <div class="font-large">永 Aa 123</div>
            <div class="font-text">The quick brown fox jumps over the lazy dog. 燧岚开发盒子文件预览。</div>
          </div>
        </div>

        <div v-else-if="isCsv" class="csv-view">
          <el-table :data="csvRows.slice(1)" size="small" height="calc(100vh - 190px)">
            <el-table-column
              v-for="(header, columnIndex) in csvRows[0] ?? []"
              :key="columnIndex"
              :label="header || `列 ${columnIndex + 1}`"
              min-width="140"
              show-overflow-tooltip
            >
              <template #default="{ row }">{{ row[columnIndex] }}</template>
            </el-table-column>
          </el-table>
        </div>

        <div v-else-if="isFolder && folderRoot" class="empty-view tree-welcome">
          <p>从左侧选择文件以预览</p>
          <span class="preview-meta">{{ treeNodes.length }} 个条目</span>
        </div>

        <div v-else-if="isFolder" class="folder-view">
          <div class="folder-bar">
            <el-button size="small" :disabled="!canFolderBack" @click="goFolder(-1)">后退</el-button>
            <el-button size="small" :disabled="!canFolderForward" @click="goFolder(1)">前进</el-button>
            <el-button v-if="data.directory" size="small" @click="openFolder(data.directory)">上级目录</el-button>
            <span class="preview-meta">{{ entries.length }} 项</span>
          </div>
          <el-table :data="entries" size="small" height="calc(100vh - 230px)" @row-dblclick="openEntry">
            <el-table-column prop="name" label="名称" min-width="260" show-overflow-tooltip />
            <el-table-column prop="kindText" label="类型" width="100" />
            <el-table-column prop="sizeText" label="大小" width="110" />
            <el-table-column prop="modified" label="修改时间" width="170" />
          </el-table>
        </div>

        <div v-else-if="isBinary" class="text-view">
          <div class="text-bar">
            <span class="preview-meta">
              {{ data.truncated ? '仅显示前 64 KB（不可编辑）' : `${data.sizeText} · 十六进制` }}
            </span>
            <div class="text-actions">
              <template v-if="!data.truncated && data.hex">
                <template v-if="hexEditing">
                  <el-button size="small" type="primary" :loading="saving" @click="saveHex">保存</el-button>
                  <el-button size="small" @click="hexEditing = false">取消</el-button>
                </template>
                <el-button v-else size="small" @click="startHexEdit">编辑</el-button>
              </template>
            </div>
          </div>
          <textarea
            v-if="hexEditing"
            v-model="hexDraft"
            class="text-editor hex-editor"
            spellcheck="false"
          />
          <pre v-else>{{ data.hexText }}</pre>
        </div>

        <div v-else-if="isText" class="text-view">
          <div class="text-bar">
            <span class="preview-meta">{{ data.encoding || '文本' }}</span>
            <div class="text-actions">
              <template v-if="canEdit">
                <template v-if="editing">
                  <el-button size="small" type="primary" :loading="saving" @click="saveText">保存</el-button>
                  <el-button size="small" @click="cancelEdit">取消</el-button>
                </template>
                <el-button v-else size="small" @click="startEdit">编辑</el-button>
              </template>
              <el-button
                v-if="kind === 'Markdown' && !editing"
                size="small"
                text
                @click="toggleMarkdown"
              >
                {{ showMarkdownRendered ? '查看源码' : '渲染 Markdown' }}
              </el-button>
              <el-button
                v-if="kind === 'WebPage' && data.fileUrl"
                size="small"
                text
                @click="showRendered = !showRendered"
              >
                {{ showRendered ? '查看源码' : '渲染网页' }}
              </el-button>
            </div>
          </div>
          <textarea
            v-if="editing"
            v-model="editText"
            class="text-editor"
            spellcheck="false"
          />
          <iframe
            v-else-if="kind === 'WebPage' && showRendered && data.fileUrl"
            :src="data.fileUrl"
            class="html-view"
            sandbox="allow-scripts"
            title="网页预览"
          />
          <div
            v-else-if="kind === 'Markdown' && showMarkdownRendered"
            class="markdown-body"
            v-html="markdownHtml"
          />
          <pre v-else>{{ data.text }}</pre>
        </div>

        <OfficePreview
          v-else-if="isDocument && data.fileUrl && officeType"
          :url="data.fileUrl"
          :type="officeType"
          :name="data.name"
        />

        <div v-else-if="isDocument" class="empty-view">
          <p>{{ data.notice || '此 Office 格式暂不支持内置预览。' }}</p>
          <el-button size="small" @click="openLegacy">用旧预览窗口打开</el-button>
        </div>

        <div v-else class="empty-view">
          <p>{{ data.notice || '没有可用的预览方式' }}</p>
          <el-button @click="openLegacy">用旧预览窗口打开</el-button>
        </div>
        </template>
        <div v-else-if="!loading" class="empty-view">没有可预览的文件</div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.preview-page {
  display: flex;
  flex-direction: column;
  height: 100vh;
  min-height: 0;
  background: var(--app-bg);
  color: var(--text);
}

.preview-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  min-height: 44px;
  padding: 6px 12px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
  cursor: default;
  user-select: none;
  -webkit-user-select: none;
}

.preview-back {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 28px;
  padding: 0;
  border: 0;
  border-radius: var(--radius-sm);
  background: transparent;
  color: var(--text-secondary);
  cursor: default;
}

.preview-back:hover {
  background: var(--hover);
  color: var(--text);
}

.preview-back svg {
  width: 16px;
  height: 16px;
  fill: currentColor;
}

.preview-title {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
}

.preview-title strong {
  overflow: hidden;
  font-size: 14px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.preview-meta {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.preview-actions {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: 2px;
}

.window-controls {
  display: inline-flex;
  align-items: center;
  align-self: stretch;
  margin-left: 6px;
  padding-left: 2px;
  border-left: 1px solid var(--border);
}

.window-control {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 34px;
  height: 28px;
  padding: 0;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text-secondary, var(--text));
  cursor: default;
}

.window-control svg {
  width: 10px;
  height: 10px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.window-control:hover {
  background: var(--surface-alt, rgba(127, 127, 127, 0.14));
  color: var(--text);
}

.window-control--close:hover {
  background: #e81123;
  color: #fff;
}

.preview-alert {
  margin: 8px 12px 0;
}

.preview-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 10px 12px 12px;
}

.image-view,
.media-view {
  display: flex;
  align-items: center;
  justify-content: center;
  height: 100%;
  min-height: 0;
}

.image-view {
  position: relative;
  overflow: hidden;
  touch-action: none;
}

.image-view img {
  max-width: 100%;
  max-height: calc(100vh - 150px);
  transform-origin: center center;
  object-fit: contain;
  cursor: grab;
  user-select: none;
  will-change: transform;
}

.image-view img.dragging {
  cursor: grabbing;
}

.image-view img.natural {
  max-width: none;
  max-height: none;
}

.image-view:fullscreen {
  background: #111;
}

.image-tools {
  position: absolute;
  left: 50%;
  bottom: 14px;
  transform: translateX(-50%);
  display: flex;
  align-items: center;
  gap: 2px;
  padding: 4px 8px;
  border: 1px solid var(--border);
  border-radius: 999px;
  background: color-mix(in srgb, var(--surface) 88%, transparent);
  backdrop-filter: blur(6px);
  box-shadow: 0 2px 10px rgba(0, 0, 0, 0.18);
}

.image-tool {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 26px;
  height: 24px;
  padding: 0 6px;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text-secondary, var(--text));
  font: inherit;
  font-size: 11px;
  cursor: default;
}

.image-tool svg {
  width: 12px;
  height: 12px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1.1;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.image-tool:hover {
  background: var(--hover);
  color: var(--text);
}

.image-tool.on {
  color: var(--accent, #2563eb);
  font-weight: 600;
}

.image-tool-divider {
  width: 1px;
  height: 14px;
  margin: 0 4px;
  background: var(--border);
}

.image-zoom {
  min-width: 40px;
  color: var(--text-muted);
  font-size: 11px;
  text-align: center;
  font-variant-numeric: tabular-nums;
}

.audio-view {
  flex-direction: column;
  gap: 12px;
}

.audio-card {
  display: flex;
  align-items: center;
  gap: 16px;
  width: min(720px, 100%);
  padding: 16px 18px;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: var(--surface);
}

.audio-cover {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 72px;
  height: 72px;
  flex-shrink: 0;
  border-radius: 50%;
  background: #252529;
  color: #8a8a92;
  font-size: 28px;
}

.audio-cover.spinning {
  animation: audio-spin 6s linear infinite;
}

@keyframes audio-spin {
  to { transform: rotate(360deg); }
}

.audio-info {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
  gap: 4px;
}

.audio-title {
  overflow: hidden;
  font-size: 16px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.audio-path {
  word-break: break-all;
}

.audio-controls {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 4px;
}

.audio-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 26px;
  height: 26px;
  flex-shrink: 0;
  padding: 0;
  border: 0;
  border-radius: 50%;
  background: transparent;
  color: var(--text-secondary, var(--text));
  cursor: default;
}

.audio-btn svg {
  width: 12px;
  height: 12px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1.2;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.audio-btn:hover {
  background: var(--hover);
  color: var(--text);
}

.audio-btn:disabled {
  opacity: 0.4;
}

.audio-btn--play {
  width: 32px;
  height: 32px;
  background: var(--accent, #2563eb);
  color: #fff;
}

.audio-btn--play:hover {
  background: var(--accent, #2563eb);
  color: #fff;
  opacity: 0.9;
}

.audio-time {
  min-width: 42px;
  color: var(--text-muted);
  font-size: 11px;
  text-align: center;
  font-variant-numeric: tabular-nums;
}

.audio-seek {
  flex: 1;
  accent-color: var(--accent, #2563eb);
}

.audio-volume {
  width: 90px;
  accent-color: var(--accent, #2563eb);
}

.audio-volume-label {
  color: var(--text-muted);
  font-size: 11px;
}

.audio-lyrics {
  width: min(720px, 100%);
  max-height: 180px;
  margin: 0;
  padding: 8px 16px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: 12px;
  background: var(--surface);
  list-style: none;
}

.audio-lyrics li {
  padding: 4px 0;
  color: var(--text-muted);
  font-size: 13px;
  line-height: 1.6;
  cursor: default;
}

.audio-lyrics li:hover {
  color: var(--text);
}

.audio-lyrics li.active {
  color: var(--accent, #2563eb);
  font-weight: 600;
}

.audio-engine {
  display: none;
}

.video-view {
  position: relative;
}

.video-view video {
  max-width: 100%;
  max-height: calc(100vh - 150px);
  border-radius: 8px;
  background: #000;
}

.video-fullscreen {
  position: absolute;
  right: 10px;
  bottom: 10px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 28px;
  padding: 0;
  border: 0;
  border-radius: 6px;
  background: color-mix(in srgb, #000 55%, transparent);
  color: #fff;
  cursor: default;
}

.video-fullscreen svg {
  width: 12px;
  height: 12px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1.2;
  stroke-linecap: round;
}

.video-fullscreen:hover {
  background: rgba(0, 0, 0, 0.75);
}

.pdf-view {
  width: 100%;
  height: calc(100vh - 150px);
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
}

.font-view {
  height: 100%;
  padding: 24px;
}

.font-large {
  margin-bottom: 18px;
  font-size: 72px;
  line-height: 1.2;
}

.font-text {
  color: var(--text-secondary);
  font-size: 20px;
  line-height: 1.8;
}

.text-view {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
}

.text-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 6px;
}

.text-actions {
  display: flex;
  align-items: center;
  gap: 4px;
}

.text-view pre,
.text-editor {
  flex: 1;
  min-height: 0;
  margin: 0;
  padding: 12px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
  color: var(--text);
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.6;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.text-editor {
  width: 100%;
  resize: none;
  outline: none;
}

.text-editor:focus {
  border-color: var(--accent, #2563eb);
}

.html-view {
  flex: 1;
  width: 100%;
  min-height: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: #fff;
}

.markdown-body {
  flex: 1;
  min-height: 0;
  padding: 18px 24px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
  color: var(--text);
  font-size: 14px;
  line-height: 1.75;
}

.markdown-body :deep(h1),
.markdown-body :deep(h2),
.markdown-body :deep(h3),
.markdown-body :deep(h4) {
  margin: 1.2em 0 0.5em;
  line-height: 1.35;
}

.markdown-body :deep(h1) { font-size: 26px; }
.markdown-body :deep(h2) { font-size: 21px; }
.markdown-body :deep(h3) { font-size: 17px; }

.markdown-body :deep(p),
.markdown-body :deep(ul),
.markdown-body :deep(ol),
.markdown-body :deep(blockquote),
.markdown-body :deep(pre),
.markdown-body :deep(table) {
  margin: 0 0 12px;
}

.markdown-body :deep(pre) {
  padding: 10px 12px;
  overflow: auto;
  border-radius: 6px;
  background: var(--surface-alt, rgba(127, 127, 127, 0.1));
  font-family: var(--font-mono);
  font-size: 12px;
}

.markdown-body :deep(code) {
  font-family: var(--font-mono);
  font-size: 0.92em;
}

.markdown-body :deep(table) {
  border-collapse: collapse;
}

.markdown-body :deep(th),
.markdown-body :deep(td) {
  padding: 5px 10px;
  border: 1px solid var(--border);
}

.markdown-body :deep(blockquote) {
  margin-left: 0;
  padding-left: 12px;
  border-left: 3px solid var(--border);
  color: var(--text-muted);
}

.markdown-body :deep(img) {
  max-width: 100%;
}

.markdown-body :deep(a) {
  color: var(--accent, #2563eb);
}

.folder-view {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.folder-bar {
  display: flex;
  align-items: center;
  gap: 10px;
}

.empty-view {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 12px;
  height: 100%;
  color: var(--text-muted);
  text-align: center;
}

.preview-detail {
  display: contents;
}

.preview-body--split {
  display: flex;
  gap: 0;
  padding: 0;
  overflow: hidden;
}

.preview-body--split .preview-detail {
  display: block;
  flex: 1;
  min-width: 0;
  min-height: 0;
  overflow: auto;
  padding: 10px 12px 12px;
}

.folder-tree-pane {
  display: flex;
  flex-direction: column;
  flex-shrink: 0;
  width: 300px;
  min-width: 220px;
  max-width: 45%;
  min-height: 0;
  border-right: 1px solid var(--border);
  background: var(--surface-alt);
}

.folder-tree-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  padding: 6px 8px 6px 12px;
  border-bottom: 1px solid var(--border);
}

.folder-tree-title {
  overflow: hidden;
  color: var(--text);
  font-size: 12px;
  font-weight: 600;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.folder-tree-actions {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: 0;
}

.folder-tree-actions :deep(.el-button) {
  padding: 4px 6px;
  font-size: 11px;
}

.folder-tree-scroll {
  flex: 1;
  min-height: 0;
}

.folder-tree {
  margin: 0;
  padding: 6px 6px 10px 0;
  list-style: none;
}

.folder-tree-empty {
  padding: 12px;
  color: var(--text-muted);
  font-size: 12px;
}

.folder-tree-note {
  padding: 4px 12px 10px;
  color: var(--text-muted);
  font-size: 11px;
}

.tree-welcome {
  gap: 6px;
}

@media (max-width: 720px) {
  .preview-body--split {
    flex-direction: column;
  }

  .folder-tree-pane {
    width: auto;
    max-width: none;
    height: 40%;
    min-height: 160px;
    border-right: 0;
    border-bottom: 1px solid var(--border);
  }
}
</style>
