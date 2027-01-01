import assert from 'node:assert/strict';
import test from 'node:test';

import { CompileToolDiagnostic, CompileToolFix, codeOf, hasRepairs, repairOf } from '../diagnostics';

const fix = (description: string, more: Partial<CompileToolFix> = {}): CompileToolFix => ({
  description,
  edits: [],
  ...more,
});

const error = (...fixes: CompileToolFix[]): CompileToolDiagnostic => ({
  severity: 'error',
  code: 'RILL0400',
  message: 'wrong',
  fixes,
});

test("TypeScript's own code is the one shown", () => {
  assert.equal(codeOf(error()), 'RILL0400');
  assert.equal(codeOf({ ...error(), externalCode: 'TS2322' }), 'TS2322');
});

// spec: CMP-DRIVER-009(2)
test('the fix is offered before any other repair', () => {
  const found = repairOf(
    error(fix('a', { state: 'holds', preservesMeaning: true }), fix('b', { state: 'the-fix', preservesMeaning: true })),
  );
  assert.equal(found?.description, 'b');
});

test('without a fix, a repair that keeps the meaning goes first', () => {
  const changes = fix('a', { state: 'holds', preservesMeaning: false });
  const keeps = fix('b', { state: 'holds', preservesMeaning: true });
  assert.equal(repairOf(error(changes, keeps))?.description, 'b');
  assert.equal(repairOf(error(changes))?.description, 'a');
});

test('a repair that does not hold or was not checked is never offered', () => {
  assert.equal(repairOf(error(fix('a', { state: 'declined' }), fix('b', { state: 'not-checked' }), fix('c'))), undefined);
  assert.equal(repairOf({ ...error(), fixes: undefined }), undefined);
});

test('caldril-compile is asked for repairs only where an error has a fix', () => {
  assert.equal(hasRepairs([error(fix('a'))]), true);
  assert.equal(hasRepairs([error(), { ...error(fix('a')), severity: 'warning' }]), false);
});
