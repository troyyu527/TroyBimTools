/** Server entry: reads .env, builds the app and listens on localhost only (N5). */
import { createApp } from './app.ts';
import { loadConfig, readEnvFile } from './config.ts';

readEnvFile();
const config = loadConfig();
const app = createApp({ config, logger: true });

try {
  await app.listen({ host: '127.0.0.1', port: config.port });
  if (!config.aps) {
    app.log.warn('APS not configured: fill in .env (see .env.example) before uploading models.');
  }
} catch (error) {
  app.log.error(error);
  process.exit(1);
}
