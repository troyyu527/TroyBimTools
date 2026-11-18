/** The app shell: shows whether the server is up and APS is configured. Pages come in later steps. */
import { useEffect, useState } from 'react';
import type { HealthAnswer } from '../shared/health.ts';
import { getHealth } from './services/api.ts';
import { ViewerPanel } from './components/ViewerPanel.tsx';

type ServerState = { kind: 'checking' } | { kind: 'up'; health: HealthAnswer } | { kind: 'down'; message: string };

export function App() {
  const [server, setServer] = useState<ServerState>({ kind: 'checking' });
  // Step 1 spike: ?urn=<base64url urn> shows a translated model; the upload page replaces this in Step 4
  const urn = new URLSearchParams(window.location.search).get('urn');

  useEffect(() => {
    let live = true;
    getHealth()
      .then((health) => live && setServer({ kind: 'up', health }))
      .catch((error: unknown) => live && setServer({ kind: 'down', message: String(error) }));
    return () => {
      live = false;
    };
  }, []);

  return (
    <main className="shell">
      <h1>BIM Health Cloud</h1>
      <p className="lead">Upload a Revit model, check it in the cloud, see the issues in 3D.</p>
      <p role="status" className={`status ${server.kind}`}>
        {server.kind === 'checking' && 'Checking the server…'}
        {server.kind === 'up' && `Server running · APS ${server.health.aps}`}
        {server.kind === 'down' && `Server not reachable (${server.message})`}
      </p>
      {urn && server.kind === 'up' && server.health.aps === 'configured' && <ViewerPanel urn={urn} />}
    </main>
  );
}
