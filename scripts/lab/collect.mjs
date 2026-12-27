// Turns what the lab has left behind into one file for the page: node scripts/lab/collect.mjs <folder with the results> <file>
//
// The story of the outage and of the interrupted records comes out of the logs in Elasticsearch, not out of the scripts that caused them.
import { readFileSync, writeFileSync } from 'node:fs';

const elastic = process.env.ELASTIC ?? 'http://127.0.0.1:9200';

async function ask(path, body) {
  const response = await fetch(`${elastic}/${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (!response.ok) throw new Error(`Elasticsearch says ${response.status}: ${await response.text()}`);
  return response.json();
}

/** All log lines that match, in the order in which they happened. It gives 10,000 at a time. */
const { id } = await ask('moving-day/_pit?keep_alive=5m', {});
async function lines(filter, fields) {
  const found = [];
  for (let after; ; ) {
    const { hits: { hits } } = await ask('_search', { size: 10000, _source: fields, query: { bool: { filter } }, pit: { id }, sort: [{ '@timestamp': 'asc' }], search_after: after });
    found.push(...hits.map(({ _source: line }) => ({ ...line, at: Date.parse(line['@timestamp']) })));
    if (hits.length < 10000) return found;
    after = hits.at(-1).sort;
  }
}

const is = (field, ...values) => ({ terms: { [`${field}.keyword`]: values } });
const lab = await lines([is('from', 'lab')], ['@timestamp', 'Message', 'Who']);
const alarms = await lines([is('from', 'alarm')], ['@timestamp', 'status', 'alerts.annotations.summary', 'alerts.annotations.cause']);
const complaints = await lines([is('LogLevel', 'Warning')], ['@timestamp', 'from', 'Message']);
const steps = await lines([is('State.Step', 'file stored', 'moved', 'already there')], ['@timestamp', 'from', 'State.Step', 'State.Record']);

const event = message => lab.find(line => line.Message.startsWith(message)) ?? fail(`The lab has never said “${message}”`);
const next = (list, after) => list.find(line => line.at > after.at) ?? fail(`Nothing more after ${after['@timestamp']}`);

/** Records whose file was stored when the mover was killed, so that another run had to begin again. */
function interrupted() {
  const kills = lab.filter(line => line.Message.endsWith(' is killed'));
  const byRecord = Map.groupBy(steps, line => line.State.Record);
  const cases = [];
  for (const [record, story] of byRecord) {
    for (const [i, line] of story.entries()) {
      if (line.State.Step !== 'file stored') continue;
      const kill = kills.find(it => it.Who === line.from && it.at > line.at);
      const ended = story.slice(i + 1).find(it => it.from === line.from && it.State.Step !== 'file stored');
      if (!kill || (ended && ended.at < kill.at)) continue;
      const moved = story.find(it => it.State.Step === 'moved' && it.at > kill.at);
      if (moved) cases.push({ record, line, kill, again: story.find(it => it.at > kill.at), moved });
      break;
    }
  }
  return cases;
}

const cases = interrupted();
const nearest = cases.toSorted((a, b) => a.moved.at - a.line.at - (b.moved.at - b.line.at))[0];
const example = nearest && {
  record: nearest.record,
  steps: [
    { at: nearest.line.at, who: nearest.line.from, what: 'stores its file' },
    { at: nearest.kill.at, who: nearest.line.from, what: 'is killed' },
    { at: nearest.again.at, who: nearest.again.from, what: 'stores the file again' },
    { at: nearest.moved.at, who: nearest.moved.from, what: 'saves the record and ticks it off' },
  ],
};

const sunday = event('Sunday begins');
const off = event('The database loses its power');
const on = event('The database has power again');
const over = event('Sunday is over'); // what moves after that has had an accident first
const moved = steps.filter(line => line.State.Step === 'moved' && line.at < over.at);
const rings = next(alarms.filter(alarm => alarm.status === 'firing'), off);
const quiet = next(alarms.filter(alarm => alarm.status === 'resolved'), rings);
const timeline = [
  { at: sunday.at, what: 'Three movers start' },
  { at: off.at, what: 'The database loses its power' },
  { at: next(complaints, off).at, what: 'The first mover notices that it gets no answer' },
  { at: rings.at, what: 'The alarm rings', says: rings.alerts[0].annotations.summary, cause: rings.alerts[0].annotations.cause },
  { at: on.at, what: 'The database has power again' },
  { at: next(moved, on).at, what: 'The first record moves again, by itself' },
  { at: quiet.at, what: 'The alarm is over' },
  { at: moved.at(-1).at, what: 'Everything has moved' },
].toSorted((a, b) => a.at - b.at);

const [folder, file] = process.argv.slice(2);
const read = name => JSON.parse(readFileSync(`${folder}/${name}.json`, 'utf8'));
writeFileSync(file, `${JSON.stringify({
  at: new Date().toISOString(),
  commit: process.env.GITHUB_SHA,
  run: process.env.GITHUB_RUN_ID && `${process.env.GITHUB_SERVER_URL}/${process.env.GITHUB_REPOSITORY}/actions/runs/${process.env.GITHUB_RUN_ID}`,
  saturday: { ...read('saturday'), check: read('saturday-check') },
  interrupted: { records: cases.length, example },
  sunday: {
    alarmAfter: seconds(off, rings),
    offFor: seconds(off, on),
    movesAgainAfter: seconds(on, next(moved, on)),
    timeline,
    check: read('sunday-check'),
  },
  accidents: read('accidents'),
  repaired: read('repaired-check'),
}, null, 2)}\n`);

function seconds(from, to) {
  return Math.round((to.at - from.at) / 100) / 10;
}

function fail(message) {
  throw new Error(message);
}
