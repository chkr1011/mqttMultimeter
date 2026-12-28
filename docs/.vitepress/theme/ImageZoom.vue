<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue'

const activeSrc = ref<string | null>(null)
const activeAlt = ref<string>('')

function handleClick(event: MouseEvent) {
  const target = event.target as HTMLElement | null
  if (!target || target.tagName !== 'IMG') return

  const img = target as HTMLImageElement
  if (img.closest('.VPNav') || img.closest('.VPHero .image-container') || img.classList.contains('no-zoom')) {
    return
  }
  if (img.closest('.vp-doc') || img.closest('.rider-card') || img.closest('.rider-split') || img.closest('.rider-wide')) {
    activeSrc.value = img.currentSrc || img.src
    activeAlt.value = img.alt || ''
  }
}

function handleKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    activeSrc.value = null
  }
}

onMounted(() => {
  document.addEventListener('click', handleClick)
  document.addEventListener('keydown', handleKeydown)
})

onUnmounted(() => {
  document.removeEventListener('click', handleClick)
  document.removeEventListener('keydown', handleKeydown)
})
</script>

<template>
  <Teleport to="body">
    <div v-if="activeSrc" class="mm-lightbox" @click="activeSrc = null">
      <img :src="activeSrc" :alt="activeAlt" />
    </div>
  </Teleport>
</template>

<style scoped>
.mm-lightbox {
  position: fixed;
  inset: 0;
  z-index: 200;
  background: rgba(10, 12, 18, 0.86);
  backdrop-filter: blur(4px);
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 28px;
  cursor: zoom-out;
}

.mm-lightbox img {
  max-width: 96vw;
  max-height: 92vh;
  border-radius: 10px;
  border: 1px solid rgba(255, 255, 255, 0.14);
  box-shadow: 0 24px 64px rgba(0, 0, 0, 0.6);
}
</style>
