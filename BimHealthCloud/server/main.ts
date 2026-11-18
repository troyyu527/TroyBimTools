/** Server entry: reads .env, creates the APS services and the app, and listens on localhost only (N5). */
import { createApp } from './app.ts';
import { loadConfig, readEnvFile } from './config.ts';
import { createApsAuth, sdkTokenRequest } from './services/apsAuth.ts';

readEnvFile();
const config = loadConfig();
const auth = config.aps ? createApsAuth(sdkTokenRequest(config.aps)) : null;
const app = createApp({ config, auth, logger: true });

try {
  await app.listen({ host: '127.0.0.1', port: config.port });
  if (!config.aps) {
    app.log.warn('APS not configured: fill in .env (see .env.example) before uploading models.');
  }
} catch (error) {
  app.log.error(error);
  process.exit(1);
}
