/** Picking a rule set for a scan, and the rule sets card: the list and uploading a rule file (checked by the engine's rules). */
import { useState } from 'react';
import type { RuleSetAnswer, RuleSetInfo } from '../../shared/api.ts';
import { MAX_RULE_FILE_KB } from '../../shared/ruleSet.ts';
import { ApiError, uploadRuleSet } from '../services/api.ts';
import type { Loaded } from '../state/useModel.ts';

export function RuleSetPicker({ ruleSets, value, onChange }: { ruleSets: Loaded<RuleSetInfo[]>; value: string; onChange: (name: string) => void }) {
  const list = ruleSets.kind === 'ready' ? ruleSets.value : [];
  return (
    <label className="picker">
      Rule set{' '}
      <select value={value} onChange={(e) => onChange(e.target.value)} disabled={list.length === 0}>
        {list.length === 0 && <option value={value}>{value}</option>}
        {list.map((r) => <option key={r.name} value={r.name}>{r.name} ({r.ruleCount} rules)</option>)}
      </select>
    </label>
  );
}

type Sending = { kind: 'idle' } | { kind: 'sending' } | { kind: 'stored'; answer: RuleSetAnswer } | { kind: 'refused'; message: string; problems: string[] };

export function RuleSetsCard({ ruleSets, onAdded }: { ruleSets: Loaded<RuleSetInfo[]>; onAdded: () => void }) {
  const [state, setState] = useState<Sending>({ kind: 'idle' });

  const send = async (file: File | undefined) => {
    if (!file) return;
    if (!/\.json$/i.test(file.name)) {
      setState({ kind: 'refused', message: `Choose a rule file (.json); "${file.name}" isn't one.`, problems: [] });
      return;
    }
    if (file.size > MAX_RULE_FILE_KB * 1024) {
      setState({ kind: 'refused', message: `A rule file can be up to ${MAX_RULE_FILE_KB} KB; this one is ${Math.ceil(file.size / 1024)} KB.`, problems: [] });
      return;
    }
    setState({ kind: 'sending' });
    try {
      setState({ kind: 'stored', answer: await uploadRuleSet(file) });
      onAdded();
    } catch (error) {
      setState({ kind: 'refused', message: (error as Error).message, problems: error instanceof ApiError ? error.problems : [] });
    }
  };

  return (
    <section className="card" aria-label="Rule sets">
      <h2>Rule sets</h2>
      {ruleSets.kind === 'error' && <p role="alert">Couldn't read the rule sets: {ruleSets.message}</p>}
      {ruleSets.kind === 'ready' && (
        <table className="plain">
          <thead><tr><th>Name</th><th>Version</th><th>Rules</th><th>From</th></tr></thead>
          <tbody>
            {ruleSets.value.map((r) => (
              <tr key={r.name}>
                <td>{r.name}</td><td>{r.version}</td><td>{r.ruleCount}</td>
                <td>{r.builtIn ? 'Model Health Checker (built in)' : `uploaded ${new Date(r.uploadedAt!).toLocaleString('en-US')}`}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className="upload">
        <label>
          Upload a rule file{' '}
          <input type="file" accept=".json" aria-label="Rule file" disabled={state.kind === 'sending'}
            onChange={(e) => { void send(e.target.files?.[0]); e.target.value = ''; }} />
        </label>
        <span className="facts">The Health Checker's format (schema 1). A file with the same "name" replaces the stored one.</span>
      </p>
      {state.kind === 'sending' && <p role="status">Checking the rules…</p>}
      {state.kind === 'stored' && (
        <div role="status">
          <p>✓ {state.answer.replaced ? 'Replaced' : 'Stored'} "{state.answer.ruleSet.name}" {state.answer.ruleSet.version} with {state.answer.ruleSet.ruleCount} rules.</p>
          {state.answer.notes.length > 0 && <ul className="problems">{state.answer.notes.map((n) => <li key={n}>{n}</li>)}</ul>}
        </div>
      )}
      {state.kind === 'refused' && (
        <div role="alert">
          <p>✖ {state.message}</p>
          {state.problems.length > 0 && <ul className="problems">{state.problems.map((p) => <li key={p}>{p}</li>)}</ul>}
        </div>
      )}
    </section>
  );
}
