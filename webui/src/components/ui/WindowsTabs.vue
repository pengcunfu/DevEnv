<script setup lang="ts">
/**
 * Windows 10 风格选项卡：对 el-tabs 的统一封装。
 *
 * 交互与 API 完全沿用 el-tabs（v-model、el-tab-pane、lazy 等），只统一外观：
 * 选中项使用深色文字 + 蓝色下划线，悬停项显示浅灰底，底部是一条 1px 分隔线，
 * 与 Windows 10 任务管理器 / 设置页的页签一致。新页面不要再直接写 el-tabs，
 * 需要自定义外观时通过 class 传入，不要复制这套 CSS。
 */
defineOptions({ inheritAttrs: false })
</script>

<template>
  <el-tabs v-bind="$attrs" class="windows-tabs">
    <slot />
  </el-tabs>
</template>

<style scoped>
.windows-tabs :deep(.el-tabs__header) {
  margin: 0 0 14px;
}

/* 页签下方的 1px 基线；选中项的下划线压在这条线上。 */
.windows-tabs :deep(.el-tabs__nav-wrap::after) {
  height: 1px;
  background: var(--border);
}

.windows-tabs :deep(.el-tabs__item) {
  height: 34px;
  padding: 0 14px;
  line-height: 34px;
  color: var(--text-secondary);
  font-size: 13px;
  font-weight: 400;
  transition: background-color 0.12s ease, color 0.12s ease;
}

.windows-tabs :deep(.el-tabs__item:hover) {
  background: var(--hover);
  color: var(--text);
}

.windows-tabs :deep(.el-tabs__item.is-active) {
  background: transparent;
  color: var(--text);
  font-weight: 600;
}

.windows-tabs :deep(.el-tabs__active-bar) {
  height: 2px;
  border-radius: 0;
  background: var(--accent);
}

/* 深色主题下悬停底色不能盖过选中态。 */
.windows-tabs :deep(.el-tabs__item.is-active:hover) {
  background: var(--hover);
}
</style>
