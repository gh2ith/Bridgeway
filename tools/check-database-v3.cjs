'use strict';

// Structural check of the compact (version 3) database model. It reads the metadata only and
// never connects to SQL Server. Run: node tools/check-database-v3.cjs
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const model = require('../docs/database-v3/database-data.js');

const root = path.resolve(__dirname, '..');
const byId = new Map(model.tables.map(t => [t.id, t]));
assert.equal(byId.size, model.tables.length, 'Table ids must be unique.');
assert.equal(model.tables.length, 28, 'The compact model has 28 tables.');

const planned = new Set(['learning', 'commerce', 'ai', 'notifications']);
assert.equal(model.tables.filter(t => !planned.has(t.group)).length, 23, '23 tables support current workflows.');
assert.equal(model.tables.filter(t => planned.has(t.group)).length, 5, '5 tables are planned.');
const expectedGroups = { core: 8, recruitment: 3, training: 6, attendance: 3, meetings: 1, support: 2, learning: 2, commerce: 1, ai: 1, notifications: 1 };
for (const group of model.groups) assert.equal(model.tables.filter(t => t.group === group.id).length, expectedGroups[group.id], `${group.id} table count`);
assert.ok(byId.has('core.UserAccount'), 'The reference page relies on core.UserAccount.');

const typeOf = (table, column) => {
  const found = table.columns.find(c => c.name === column);
  assert.ok(found, `${table.id} has no column ${column}`);
  return found;
};
const sameSet = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);

let fkCount = 0;
for (const t of model.tables) {
  const names = new Set();
  for (const c of t.columns) { assert.ok(!names.has(c.name), `${t.id} repeats column ${c.name}`); names.add(c.name); }
  for (const key of [t.primaryKey, ...t.uniqueKeys, ...t.indexes]) for (const col of key.columns) typeOf(t, col);
  for (const key of t.primaryKey.columns) assert.equal(typeOf(t, key).nullable, false, `${t.id} primary key column ${key} must be NOT NULL`);
  const constraintNames = [t.primaryKey.name, ...t.uniqueKeys.map(k => k.name), ...t.checks.map(k => k.name), ...t.foreignKeys.map(k => k.name)];
  assert.equal(new Set(constraintNames).size, constraintNames.length, `${t.id} repeats a constraint name`);
  for (const fk of t.foreignKeys) {
    fkCount++;
    const target = byId.get(fk.target);
    assert.ok(target, `${t.id}.${fk.name} targets missing table ${fk.target}`);
    assert.equal(fk.columns.length, fk.targetColumns.length, `${fk.name} column counts differ`);
    // SQL Server requires the referenced columns to be exactly a primary key or an unfiltered unique key.
    const keys = [target.primaryKey, ...target.uniqueKeys, ...target.indexes.filter(i => i.unique && !i.filter)];
    assert.ok(keys.some(k => sameSet(k.columns, fk.targetColumns)), `${fk.name} does not reference a key of ${fk.target}`);
    fk.columns.forEach((col, i) => {
      const a = typeOf(t, col), b = typeOf(target, fk.targetColumns[i]);
      assert.equal(a.type, b.type, `${fk.name}: ${t.id}.${col} (${a.type}) differs from ${fk.target}.${fk.targetColumns[i]} (${b.type})`);
    });
  }
}

// Every table named in an example query must exist.
for (const query of model.queries) {
  for (const match of query.sql.matchAll(/\b(?:FROM|JOIN)\s+([a-z]+\.[A-Za-z]+)/g)) assert.ok(byId.has(match[1]), `Query ${query.id} uses missing table ${match[1]}`);
}
assert.equal(model.queries.length, 12, 'The model keeps 12 read examples.');
for (const rule of model.rules) for (const name of rule.enforcement.match(/\b(?:College|ListingVersion|MeetingRevision|AttendanceEvent|OrderItem|DeliveryAttempt)\b(?!\s+administrator)/g) || []) {
  if (name !== 'College') assert.fail(`Rule "${rule.title}" mentions a table that no longer exists: ${name}`);
}

// The generated script must contain every table, key and index once.
const sql = model.ddl();
assert.equal((sql.match(/CREATE TABLE /g) || []).length, 28);
assert.equal((sql.match(/WITH CHECK ADD CONSTRAINT/g) || []).length, fkCount);
assert.equal((sql.match(/CREATE (?:UNIQUE )?INDEX /g) || []).length, model.tables.reduce((n, t) => n + t.indexes.length, 0));
assert.match(sql, /CREATE TRIGGER \[core\]\.\[TR_History_AppendOnly\]/);
assert.ok(!/password/i.test(sql.replace(/No passwords\./g, '')), 'The schema must not hold passwords.');

// The reference page copies must match the source.
for (const dir of [path.join(root, 'src/Bridgeway.Web/wwwroot/page-assets/database-reference-v3')]) {
  if (!fs.existsSync(dir)) continue;
  for (const file of ['database-data.js', 'database.js', 'database.css']) {
    assert.equal(fs.readFileSync(path.join(dir, file), 'utf8'), fs.readFileSync(path.join(root, 'docs/database-v3', file), 'utf8'), `${file} differs from docs/database-v3`);
  }
}

const totals = {
  tables: model.tables.length, columns: model.tables.reduce((n, t) => n + t.columns.length, 0), foreignKeys: fkCount,
  checks: model.tables.reduce((n, t) => n + t.checks.length, 0), indexes: model.tables.reduce((n, t) => n + t.indexes.length, 0)
};
console.log('Database v3 structure is consistent:', JSON.stringify(totals));
