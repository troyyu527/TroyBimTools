/** The app shell: the server's status, navigation, and the page for the current #route. */
import { useEffect, useState } from 'react';
import type { HealthAnswer } from '../shared/health.ts';
import { getHealth } from './services/api.ts';
import { HomePage } from './pages/HomePage.tsx';
import { ModelPage } from './pages/ModelPage.tsx';
import { UsagePage } from './pages/UsagePage.tsx';

type ServerState = { kind: 'checking' } | { kind: 'up'; health: HealthAnswer } | { kind: 'down'; message: string };
export type Route = { page: 'home' } | { page: 'model'; id: number } | { page: 'usage' };

/** "#/models/3" → model 3; "#/usage" → usage; anything else → home. */
export function parseRoute(hash: string): Route {
  const model = /^#\/models\/(\d+)$/.exec(hash);
  if (model) return { page: 'model', id: Number(model[1]) };
  if (hash === '#/usage') return { page: 'usage' };
  return { page: 'home' };
}

function useHash(): [string, (hash: string) => void] {
  const [hash, setHash] = useState(window.location.hash);
  useEffect(() => {
    const changed = () => setHash(window.location.hash);
    window.addEventListener('hashchange', changed);
    return () => window.removeEventListener('hashchange', changed);
  }, []);
  return [hash, (next) => { window.location.hash = next; }];
}

export function App() {
  const [server, setServer] = useState<ServerState>({ kind: 'checking' });
  const [hash, navigate] = useHash();
  const route = parseRoute(hash);

  useEffect(() => {
    let live = true;
    getHealth()
      .then((health) => live && setServer({ kind: 'up', health }))
      .catch((error: unknown) => live && setServer({ kind: 'down', message: String(error) }));
    return () => {
      live = false;
    };
  }, []);

  const apsReady = server.kind === 'up' && server.health.aps === 'configured';
  return (
    <main className="shell">
      <header className="top">
        <h1><a href="#/">BIM Health Cloud</a></h1>
        <nav><a href="#/">Models</a> · <a href="#/usage">Usage</a></nav>
        <p role="status" className={`status ${server.kind}`}>
          {server.kind === 'checking' && 'Checking the server…'}
          {server.kind === 'up' && `Server running · APS ${server.health.aps}`}
          {server.kind === 'down' && `Server not reachable (${server.message})`}
        </p>
      </header>
      {server.kind === 'up' && !apsReady && (
        <p role="alert" className="banner">
          APS isn't configured, so models can't be uploaded, checked or shown in 3D. Set APS_CLIENT_ID, APS_CLIENT_SECRET,
          APS_BUCKET and DA_NICKNAME in the server's .env (see .env.example) and restart it. Models already checked are still listed.
        </p>
      )}
      {server.kind === 'down' && (
        <p role="alert" className="banner">The server isn't answering. Start it with <code>npm run dev</code>, then reload this page.</p>
      )}
      {server.kind === 'up' && route.page === 'home' && <HomePage apsReady={apsReady} navigate={navigate} />}
      {server.kind === 'up' && route.page === 'model' && <ModelPage key={route.id} id={route.id} apsReady={apsReady} />}
      {server.kind === 'up' && route.page === 'usage' && <UsagePage />}
    </main>
  );
}
