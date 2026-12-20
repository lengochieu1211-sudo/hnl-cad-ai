import { readFileSync } from 'node:fs';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

// Android's Gradle version is authoritative; never use the web package version.
const gradle = readFileSync(new URL('../android/app/build.gradle.kts', import.meta.url), 'utf8');
const version = gradle.match(/^\s*versionName\s*=\s*"([^"]+)"/m)?.[1];
const versionCode = gradle.match(/^\s*versionCode\s*=\s*(\d+)/m)?.[1];
if (!version || !versionCode) throw new Error('Missing HNL CAD Android version metadata');
const epoch = process.env.SOURCE_DATE_EPOCH;
const buildDate = epoch === undefined ? new Date() : new Date(Number(epoch) * 1000);

export default defineConfig(({ mode }) => ({
  define: {
    __CAD_BUILD__: JSON.stringify({
      version, versionCode,
      builtAt: mode === 'development' ? null : buildDate.toISOString(),
    }),
  },
  base: './',
  plugins: [react(), tailwindcss()],
  optimizeDeps: {
    exclude: ['@mlightcad/libredwg-web', 'web-ifc'],
  },
  worker: {
    format: 'es',
  },
  build: {
    outDir: 'dist',
    assetsDir: 'assets',
    target: 'es2022',
    chunkSizeWarningLimit: 6000,
  },
  server: {
    host: '0.0.0.0',
    port: 5173,
  },
}));
