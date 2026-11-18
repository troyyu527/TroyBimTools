/** Server entry: wires the server from .env and listens on localhost only (N5); unfinished jobs continue. */
import { createServer } from './server.ts';
import { errorMessage } from './services/jobRunner.ts';

const { config, app, oss, runner, close } = createServer();

async function shutDown(): Promise<void> {
  await close();
  process.exit(0);
}
process.once('SIGINT', shutDown);
process.once('SIGTERM', shutDown);

try {
  await app.listen({ host: '127.0.0.1', port: config.port });
  if (!config.aps) {
    app.log.warn('APS not configured: fill in .env (see .env.example) before uploading models.');
  }
  if (oss) {
    try {
      app.log.info(`OSS bucket ${config.aps!.bucket}: ${await oss.ensureBucket()}.`);
    } catch (error) {
      app.log.warn(`OSS bucket check failed: ${errorMessage(error)}`);
    }
  }
  runner?.resumeAll();
} catch (error) {
  app.log.error(errorMessage(error));
  process.exit(1);
}
