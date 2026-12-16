'use strict';

// Read-only comparison of a live SQL Server database with the compact (version 3) metadata.
// It compares columns, types, nullability, defaults, keys, foreign keys, checks, indexes and the trigger.
// Usage: node tools/compare-database-v3.cjs <DatabaseName>
const { execFileSync } = require('node:child_process');
const model = require('../docs/database-v3/database-data.js');

const database = process.argv[2];
if (!database) { console.error('Usage: node tools/compare-database-v3.cjs <DatabaseName>'); process.exit(2); }
if (!/^[A-Za-z0-9_]+$/.test(database)) { console.error('Invalid database name.'); process.exit(2); }

const SEP = '~';
function rows(sql) {
  const out = execFileSync('sqlcmd', ['-S', 'localhost', '-E', '-C', '-d', database, '-h', '-1', '-W', '-w', '8000', '-s', SEP, '-Q', 'SET NOCOUNT ON; ' + sql], { encoding: 'utf8', maxBuffer: 64e6 });
  return out.split(/\r?\n/).filter(l => l.trim().length).map(l => l.split(SEP));
}

const failures = [];
const note = (kind, text) => failures.push(`${kind}: ${text}`);
const norm = s => String(s).replace(/[\[\]()\s]/g, '').replace(/N'/g, "'").toLowerCase();
const tableKey = t => `${t.schema}.${t.name}`;
const expectedTables = new Map(model.tables.map(t => [tableKey(t), t]));

// Tables
const liveTables = new Set(rows("SELECT s.name+'.'+t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE t.name<>'__EFMigrationsHistory' AND SCHEMA_NAME(t.schema_id)<>'identity'").map(r => r[0]));
for (const k of expectedTables.keys()) if (!liveTables.has(k)) note('missing table', k);
for (const k of liveTables) if (!expectedTables.has(k)) note('unexpected table', k);

// Columns
const liveCols = new Map();
for (const r of rows("SELECT s.name+'.'+t.name, c.name, ty.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.types ty ON ty.user_type_id=c.user_type_id WHERE t.name<>'__EFMigrationsHistory' AND SCHEMA_NAME(t.schema_id)<>'identity'")) {
  liveCols.set(r[0] + '.' + r[1], { type: r[2], bytes: +r[3], precision: +r[4], scale: +r[5], nullable: r[6] === '1', identity: r[7] === '1' });
}
function expectedType(type) {
  const m = /^(\w+)(?:\((max|\d+)(?:,(\d+))?\))?$/.exec(type);
  const [, name, a, b] = m;
  if (name === 'rowversion') return { type: 'timestamp' };
  if (name === 'nvarchar') return { type: 'nvarchar', bytes: a === 'max' ? -1 : +a * 2 };
  if (name === 'char') return { type: 'char', bytes: +a };
  if (name === 'binary') return { type: 'binary', bytes: +a };
  if (name === 'decimal') return { type: 'decimal', precision: +a, scale: +b };
  if (name === 'datetime2') return { type: 'datetime2', scale: +a };
  return { type: name };
}
for (const t of model.tables) {
  for (const c of t.columns) {
    const key = `${tableKey(t)}.${c.name}`, live = liveCols.get(key);
    if (!live) { note('missing column', key); continue; }
    const e = expectedType(c.type);
    if (live.type !== e.type) note('column type', `${key} is ${live.type}, expected ${e.type}`);
    for (const f of ['bytes', 'precision', 'scale']) if (e[f] !== undefined && live[f] !== e[f]) note('column ' + f, `${key} is ${live[f]}, expected ${e[f]}`);
    if (live.nullable !== !!c.nullable && c.type !== 'rowversion') note('nullability', `${key} nullable=${live.nullable}, expected ${!!c.nullable}`);
    if (live.identity !== !!c.identity) note('identity', `${key} identity=${live.identity}, expected ${!!c.identity}`);
  }
  const expectedNames = new Set(t.columns.map(c => c.name));
  for (const k of liveCols.keys()) if (k.startsWith(tableKey(t) + '.') && !expectedNames.has(k.slice(tableKey(t).length + 1))) note('unexpected column', k);
}

// Defaults (compared by presence and normalised text)
const liveDefaults = new Map(rows("SELECT s.name+'.'+t.name+'.'+c.name, d.definition FROM sys.default_constraints d JOIN sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id JOIN sys.tables t ON t.object_id=c.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id").map(r => [r[0], r.slice(1).join(SEP)]));
for (const t of model.tables) for (const c of t.columns) {
  const key = `${tableKey(t)}.${c.name}`, live = liveDefaults.get(key);
  if (c.default === undefined) { if (live !== undefined) note('unexpected default', `${key} ${live}`); continue; }
  if (live === undefined) { note('missing default', `${key} expected ${c.default}`); continue; }
  if (norm(live) !== norm(c.default)) note('default', `${key} is ${live}, expected ${c.default}`);
}

// Primary and unique keys
const liveKeys = new Map();
for (const r of rows("SELECT kc.name, kc.type, s.name+'.'+t.name, STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.key_constraints kc JOIN sys.tables t ON t.object_id=kc.parent_object_id JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.index_columns ic ON ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.key_ordinal>0 AND t.name<>'__EFMigrationsHistory' AND SCHEMA_NAME(t.schema_id)<>'identity' GROUP BY kc.name, kc.type, s.name, t.name")) liveKeys.set(r[0], { type: r[1].trim(), table: r[2], cols: r[3] });
const expectedKeys = new Map();
for (const t of model.tables) {
  expectedKeys.set(t.primaryKey.name, { type: 'PK', table: tableKey(t), cols: t.primaryKey.columns.join(',') });
  for (const u of t.uniqueKeys) expectedKeys.set(u.name, { type: 'UQ', table: tableKey(t), cols: u.columns.join(',') });
}
for (const [name, e] of expectedKeys) {
  const l = liveKeys.get(name);
  if (!l) note('missing key', `${name} on ${e.table}`);
  else if (l.type !== e.type || l.table !== e.table || l.cols !== e.cols) note('key differs', `${name}: live ${l.type} ${l.table} (${l.cols}), expected ${e.type} ${e.table} (${e.cols})`);
}
for (const name of liveKeys.keys()) if (!expectedKeys.has(name)) note('unexpected key', name);

// Foreign keys
const liveFks = new Map();
for (const r of rows("SELECT fk.name, ps.name+'.'+pt.name, rs.name+'.'+rt.name, fk.delete_referential_action, fk.update_referential_action, STRING_AGG(pc.name, ',') WITHIN GROUP (ORDER BY fkc.constraint_column_id), STRING_AGG(rc.name, ',') WITHIN GROUP (ORDER BY fkc.constraint_column_id) FROM sys.foreign_keys fk JOIN sys.tables pt ON pt.object_id=fk.parent_object_id JOIN sys.schemas ps ON ps.schema_id=pt.schema_id JOIN sys.tables rt ON rt.object_id=fk.referenced_object_id JOIN sys.schemas rs ON rs.schema_id=rt.schema_id JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id=fk.object_id JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE pt.name<>'__EFMigrationsHistory' AND SCHEMA_NAME(pt.schema_id)<>'identity' GROUP BY fk.name, ps.name, pt.name, rs.name, rt.name, fk.delete_referential_action, fk.update_referential_action")) liveFks.set(r[0], { parent: r[1], ref: r[2], del: r[3], upd: r[4], cols: r[5], refCols: r[6] });
const byId = new Map(model.tables.map(t => [t.id, t]));
const expectedFks = new Map();
for (const t of model.tables) for (const fk of t.foreignKeys) expectedFks.set(fk.name, { parent: tableKey(t), ref: tableKey(byId.get(fk.target)), cols: fk.columns.join(','), refCols: fk.targetColumns.join(',') });
for (const [name, e] of expectedFks) {
  const l = liveFks.get(name);
  if (!l) { note('missing foreign key', name); continue; }
  if (l.parent !== e.parent || l.ref !== e.ref || l.cols !== e.cols || l.refCols !== e.refCols) note('foreign key differs', `${name}: live ${l.parent}(${l.cols})->${l.ref}(${l.refCols}), expected ${e.parent}(${e.cols})->${e.ref}(${e.refCols})`);
  if (l.del !== '0' || l.upd !== '0') note('foreign key action', `${name} is not NO ACTION`);
}
for (const name of liveFks.keys()) if (!expectedFks.has(name)) note('unexpected foreign key', name);

// Check constraints are compared by name and table. SQL Server rewrites the expression text it stores
// (IN becomes OR, BETWEEN becomes two comparisons), so the rules themselves are verified by behaviour tests.
const liveChecks = new Map(rows("SELECT cc.name, s.name+'.'+t.name FROM sys.check_constraints cc JOIN sys.tables t ON t.object_id=cc.parent_object_id JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE t.name<>'__EFMigrationsHistory' AND SCHEMA_NAME(t.schema_id)<>'identity'").map(r => [r[0], r[1]]));
const expectedChecks = new Map();
for (const t of model.tables) for (const c of t.checks) expectedChecks.set(c.name, tableKey(t));
for (const [name, table] of expectedChecks) {
  if (!liveChecks.has(name)) note('missing check', name);
  else if (liveChecks.get(name) !== table) note('check on wrong table', name);
}
for (const name of liveChecks.keys()) if (!expectedChecks.has(name)) note('unexpected check', name);

// Explicit indexes (not primary key or unique constraint)
const liveIdx = new Map();
for (const r of rows("SELECT i.name, s.name+'.'+t.name, i.is_unique, ISNULL(i.filter_definition,''), STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.indexes i JOIN sys.tables t ON t.object_id=i.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id AND ic.key_ordinal>0 JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.is_primary_key=0 AND i.is_unique_constraint=0 AND i.type>0 AND t.name<>'__EFMigrationsHistory' AND SCHEMA_NAME(t.schema_id)<>'identity' GROUP BY i.name, s.name, t.name, i.is_unique, i.filter_definition")) liveIdx.set(r[0], { table: r[1], unique: r[2] === '1', filter: r[3] || '', cols: r[4] });
const expectedIdx = new Map();
for (const t of model.tables) for (const ix of t.indexes) expectedIdx.set(ix.name, { table: tableKey(t), unique: !!ix.unique, filter: ix.filter || '', cols: ix.columns.join(',') });
for (const [name, e] of expectedIdx) {
  const l = liveIdx.get(name);
  if (!l) { note('missing index', `${name} on ${e.table} (${e.cols})`); continue; }
  if (l.table !== e.table || l.unique !== e.unique || l.cols !== e.cols || norm(l.filter) !== norm(e.filter)) note('index differs', `${name}: live ${l.table} unique=${l.unique} (${l.cols}) [${l.filter}], expected unique=${e.unique} (${e.cols}) [${e.filter}]`);
}
for (const name of liveIdx.keys()) if (!expectedIdx.has(name)) note('unexpected index', `${name} on ${liveIdx.get(name).table} (${liveIdx.get(name).cols})`);

// Sign-in tables (ASP.NET Identity, no roles) live in the identity schema and are checked by name only.
const liveIdentity = new Set(rows("SELECT t.name FROM sys.tables t WHERE SCHEMA_NAME(t.schema_id)='identity'").map(r => r[0]));
const expectedIdentity = ['User', 'UserClaim', 'UserLogin', 'UserToken'];
if (liveIdentity.size > 0 || process.argv.includes('--identity')) {
  for (const n of expectedIdentity) if (!liveIdentity.has(n)) note('missing identity table', n);
  for (const n of liveIdentity) if (!expectedIdentity.includes(n)) note('unexpected identity table', n);
  const idCols = new Set(rows("SELECT c.name FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id WHERE SCHEMA_NAME(t.schema_id)='identity' AND t.name='User'").map(r => r[0]));
  for (const n of ['Id', 'Email', 'PasswordHash', 'SecurityStamp', 'LockoutEnd', 'AccessFailedCount', 'MustChangePassword']) if (!idCols.has(n)) note('missing identity column', 'User.' + n);
  const idFk = rows("SELECT fk.name FROM sys.foreign_keys fk WHERE fk.name='FK_User_Id_UserAccount'");
  if (!idFk.length) note('missing foreign key', 'FK_User_Id_UserAccount');
}

// Trigger
const liveTriggers = rows("SELECT tr.name, s.name+'.'+t.name, tr.is_instead_of_trigger FROM sys.triggers tr JOIN sys.tables t ON t.object_id=tr.parent_id JOIN sys.schemas s ON s.schema_id=t.schema_id");
for (const tr of model.triggers) if (!liveTriggers.some(r => r[0] === tr.name && r[1] === tr.table && r[2] === '1')) note('missing trigger', tr.name);
for (const r of liveTriggers) if (!model.triggers.some(tr => tr.name === r[0])) note('unexpected trigger', r[0]);

console.log(`Compared ${database} with the v3 model: ${model.tables.length} tables, ${expectedKeys.size} keys, ${expectedFks.size} foreign keys, ${expectedChecks.size} checks, ${expectedIdx.size} indexes, ${model.triggers.length} trigger.`);
if (failures.length) {
  console.log(`${failures.length} difference(s):`);
  for (const f of failures) console.log(' - ' + f);
  process.exit(1);
}
console.log('The live catalogue matches the model.');
