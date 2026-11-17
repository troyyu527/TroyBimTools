/// <reference types="vitest/config" />
/** Vite (client dev server and build) and Vitest settings; the dev server forwards /api to the local server. */
import { fileURLToPath } from 'node:url';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

const projectRoot = fileURLToPath(new URL('.', import.meta.url));

export default defineConfig({
  root: 'client',
  plugins: [react()],
  server: {
    host: '127.0.0.1',
    port: 5173,
    strictPort: true,
    proxy: { '/api': `http://127.0.0.1:${process.env.PORT ?? 3000}` },
  },
  build: { outDir: '../dist', emptyOutDir: true },
  test: {
    root: projectRoot,
    dir: '.ai/tests',
  },
});
