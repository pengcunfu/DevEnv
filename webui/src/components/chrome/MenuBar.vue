<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useCatalogStore } from '@/stores/catalog'

const router = useRouter()
const route = useRoute()
const catalog = useCatalogStore()

/** 主页放在工具菜单之前，当前路由高亮。 */
const activeHome = computed(() => route.path === '/')

/** 实用工具是工具目录的唯一菜单入口，其余分组从目录页页签进入。 */
const menuGroups = computed(() => catalog.groups.filter(group => group.inMenu))

/** 进入工具目录的任意页签都保持入口高亮，包括切到系统维护 / 系统工具时。 */
const activeGroup = computed(() => {
  if (!route.path.startsWith('/catalog/'))
    return ''
  const current = String(route.params.group ?? '')
  return menuGroups.value.some(group => group.id === current)
    ? current
    : menuGroups.value[0]?.id ?? ''
})

/** 语音输入是独立一级菜单，直接进入工具页。 */
const activeVoice = computed(() => route.path === '/tools/voice-input')

/** 开发环境 / 熔岩环境作为一级菜单放在工具菜单之后，当前路由高亮。 */
const activeWorkspace = computed(() => (route.path === '/devenv' || route.path === '/lava' ? route.path : ''))
</script>

<template>
  <nav class="menu-bar" data-testid="menu-bar">
    <div class="menu-left">
      <button
        class="menu-title"
        :class="{ active: activeHome }"
        type="button"
        data-testid="menu-home"
        @click="router.push('/')"
      >
        主页
      </button>

      <button
        v-for="group in menuGroups"
        :key="group.id"
        class="menu-title"
        :class="{ active: activeGroup === group.id }"
        type="button"
        :data-menu-group="group.id"
        :data-testid="`menu-group-${group.id}`"
        @click="router.push(`/catalog/${group.id}`)"
      >
        {{ group.title }}
      </button>

      <button
        class="menu-title"
        :class="{ active: activeVoice }"
        type="button"
        data-testid="menu-voice-input"
        @click="router.push('/tools/voice-input')"
      >
        语音输入
      </button>

      <button
        class="menu-title"
        :class="{ active: activeWorkspace === '/devenv' }"
        type="button"
        data-testid="menu-devenv"
        @click="router.push('/devenv')"
      >
        开发环境
      </button>
      <button
        class="menu-title"
        :class="{ active: activeWorkspace === '/lava' }"
        type="button"
        data-testid="menu-lava"
        @click="router.push('/lava')"
      >
        熔岩环境
      </button>
    </div>

    <div class="menu-right">
      <button class="menu-title" type="button" data-testid="menu-settings" @click="router.push('/settings')">
        设置
      </button>
      <button class="menu-title" type="button" data-testid="menu-help" @click="router.push('/about')">
        帮助
      </button>
    </div>
  </nav>
</template>

<style scoped>
.menu-bar {
  display: flex;
  flex-wrap: nowrap;
  align-items: center;
  gap: 6px;
  height: 38px;
  padding: 0 10px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
  user-select: none;
}

.menu-left,
.menu-right {
  display: flex;
  align-items: center;
  gap: 2px;
}

.menu-left {
  flex: 1;
  min-width: 0;
}

.menu-right {
  flex-shrink: 0;
}

.menu-title {
  height: 30px;
  padding: 0 11px;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 13px;
  cursor: default;
}

.menu-title:hover {
  background: var(--hover);
}

.menu-title.active {
  background: var(--accent-soft);
  color: var(--accent);
}
</style>
