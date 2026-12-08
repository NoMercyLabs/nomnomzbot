<!--
  Your new widget

  Have fun making changes to this file and make it your own!

  Try this first: in defineSettings, change 'Your widget is live 🎉' to your own text and save.
  Settings:       each line in defineSettings is a field in this widget's settings form.
  Broke it?       open History in the editor and go back to an older version.
-->
<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue';

const settings = NomNomz.defineSettings({
  welcome: 'Your widget is live 🎉',
  color: field.color('#ffffff'),
});

const newestFollower = ref('');

const line = computed(() =>
  newestFollower.value
    ? `💜 ${newestFollower.value} followed!`
    : settings.welcome);

function onFollow(follow: NnzWidgetEventMap['follow']): void {
  newestFollower.value = follow.displayName;
}

onMounted(() => {
  NomNomz.on('follow', onFollow);
});

onUnmounted(() => {
  NomNomz.off('follow', onFollow);
});
</script>

<template>
  <div class="stage" :style="{ color: settings.color }">
    <h1>{{ line }}</h1>
  </div>
</template>

<style scoped>
.stage {
  position: fixed;
  inset: 0;
  display: grid;
  place-items: center;
  text-align: center;
  font-family: system-ui, -apple-system, sans-serif;
}

h1 {
  margin: 0;
  font-size: 42px;
  text-shadow: 0 2px 8px rgba(0, 0, 0, 0.5);
}
</style>
