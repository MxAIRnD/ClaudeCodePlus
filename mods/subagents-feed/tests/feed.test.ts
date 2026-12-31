import type { AgentInfo } from 'claude-code'
import { expect, mock, test } from 'claude-code/testing'

import type { FeedAgent } from '../types'
import {
  BEAT_MS,
  FIGURES_MS,
  KEEP,
  activityOf,
  describeFeed,
  feedJson,
  feedPath,
  isDue,
  isLive,
  merge,
  parseFeed,
  resultOf,
  settle,
  shapeOf,
  statusOf,
  stopFolder,
  titleOf,
  withAnswers,
  withDoings,
} from '../hooks/register'

/** The desktop app's id of a session, as CLAUDE_CODE_HOST_SESSION_ID carries it. */
const HOST = 'local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b'

/** An agent as the engine's list has it. */
const listed = (over: Partial<AgentInfo> = {}): AgentInfo => ({
  id: 'a1',
  description: 'Code review of the launcher | Opus 5.6 high | full tools',
  type: 'opus56-high',
  status: 'running',
  kind: 'local_agent',
  taskStatus: 'running',
  label: 'Reading launcher.ts',
  startTime: 1_000,
  cwd: '/',
  model: 'claude-opus-5-6',
  effort: 'high',
  tokenCount: 84_200,
  tokenSamples: [],
  hasRow: true,
  ...over,
})

/** The same agent as the feed carries it, first seen at 5000. */
const fed = (over: Partial<FeedAgent> = {}): FeedAgent => ({
  id: 'a1',
  title: 'Code review of the launcher',
  description: 'Code review of the launcher | Opus 5.6 high | full tools',
  type: 'opus56-high',
  source: 'list',
  model: 'claude-opus-5-6',
  effort: 'high',
  status: 'running',
  startedAt: 1_000,
  endedAt: null,
  activeAt: 5_000,
  tokens: 84_200,
  costUsd: null,
  activity: 'Reading launcher.ts',
  result: '',
  ...over,
})

const ended = (over: Partial<FeedAgent> = {}): FeedAgent => fed({ status: 'completed', endedAt: 9_000, activeAt: 9_000, activity: '', ...over })

test('the title is the description up to its first bar', async () => {
  expect(titleOf('Fix the tests | Opus 5.6 high | full')).toBe('Fix the tests')
  expect(titleOf('Fix the tests')).toBe('Fix the tests')
  expect(titleOf('  Fix a|b  ')).toBe('Fix a|b')
  // nothing before the bar: the whole description
  expect(titleOf(' | Opus 5.6')).toBe('| Opus 5.6')
})

test('the result is the first telling line of the answer', async () => {
  expect(resultOf('Model: claude-opus-5-6\n\nAll 12 tests pass.\nMore.')).toBe('All 12 tests pass.')
  expect(resultOf('**Model:** claude-opus-5-6\nDone.')).toBe('Done.')
  expect(resultOf('\n\n## Findings\ntext')).toBe('Findings')
  expect(resultOf('All 12 tests pass.\nmodel: x')).toBe('All 12 tests pass.')
  // nothing but the model line: that line
  expect(resultOf('model: claude-opus-5-6')).toBe('model: claude-opus-5-6')
  expect(resultOf('')).toBe('')
  expect(resultOf('x'.repeat(400)).length).toBe(300)
})

test('a result cut through an emoji loses the half that is left', async () => {
  const letters = 'x'.repeat(299)
  const cut = resultOf(`${letters}\u{1F600} and more`)
  expect(cut).toBe(letters)
  expect(JSON.stringify(cut)).not.toContain('\\ud83d')
  // a whole emoji at the very end of the cut stays
  expect(resultOf(`${'x'.repeat(298)}\u{1F600} and more`)).toBe(`${'x'.repeat(298)}\u{1F600}`)
})

test('a tool call reads as its name and the first telling text of its input', async () => {
  // each source of the text, the preferred one first; without it the next one speaks
  const sources: [string, string, string][] = [
    ['description', 'Run the test suite', 'Run the test suite'],
    ['file_path', 'C:\\Work\\src\\FeedFile.cs', 'FeedFile.cs'],
    ['notebook_path', '/home/tester/plots.ipynb', 'plots.ipynb'],
    ['command', 'dotnet test', 'dotnet test'],
    ['pattern', 'lastFocusedAt', 'lastFocusedAt'],
    ['query', 'select:Read', 'select:Read'],
    ['url', 'https://example.com/docs', 'https://example.com/docs'],
    ['prompt', 'List the headings', 'List the headings'],
  ]
  for (let i = 0; i < sources.length; i++) {
    // the less preferred ones come first in the input: its order does not matter
    const input = Object.fromEntries(sources.slice(i).reverse().map(([key, value]) => [key, value]))
    expect(activityOf({ name: 'Tool', input })).toBe(`Tool: ${sources[i]![2]}`)
  }
  // an empty text and one that is no string are passed over
  expect(activityOf({ name: 'Bash', input: { description: '', file_path: 7, command: 'git status' } })).toBe('Bash: git status')
})

test('a file is named without its folders, Windows and POSIX', async () => {
  for (const path of ['C:\\Work\\src\\FeedFile.cs', 'C:/Work/src/FeedFile.cs', '/home/tester/src/FeedFile.cs', 'FeedFile.cs']) {
    expect(activityOf({ name: 'Read', input: { file_path: path } })).toBe('Read: FeedFile.cs')
  }
})

test('a tool call is one line of at most 160 characters and never ends in half an emoji', async () => {
  expect(activityOf({ name: 'Bash', input: { command: '\n  cd /work\nnpm test\n' } })).toBe('Bash: cd /work')
  expect(activityOf({ name: 'Bash', input: { command: 'x'.repeat(400) } })).toBe(`Bash: ${'x'.repeat(154)}`)
  // the limit falls inside the emoji: the half goes
  expect(activityOf({ name: 'Bash', input: { command: `${'x'.repeat(153)}\u{1F600} and more` } })).toBe(`Bash: ${'x'.repeat(153)}`)
  // a whole emoji at the very end of the cut stays
  expect(activityOf({ name: 'Bash', input: { command: `${'x'.repeat(152)}\u{1F600} and more` } })).toBe(`Bash: ${'x'.repeat(152)}\u{1F600}`)
})

test('a tool call whose input says nothing is its bare name', async () => {
  for (const input of [null, undefined, 'ls', 7, {}, { limit: 5 }, { command: ' \n ' }]) expect(activityOf({ name: 'TaskList', input })).toBe('TaskList')
})

test('what a step was heard to do is put on a running agent without an activity, and on no other', async () => {
  const doings = new Map([
    ['a1', 'Bash: Run the test suite'],
    ['a2', ''],
  ])
  expect(withDoings([fed({ activity: '' })], doings)).toEqual([fed({ activity: 'Bash: Run the test suite' })])
  expect(withDoings([fed({ activity: '', status: 'waiting' })], doings)[0]?.activity).toBe('Bash: Run the test suite')
  // it has one, it ended, nothing was heard, an empty text was heard
  const others = [fed(), ended(), fed({ id: 'a3', activity: '' }), fed({ id: 'a2', activity: '' })]
  expect(withDoings(others, doings)).toEqual(others)
})

test('the activity is the label where it says something, else the one the agent had; an ended agent has none', async () => {
  const same = listed().description
  const before = [fed({ activity: 'Bash: Run the test suite' })]
  expect(merge(before, [listed({ label: '\n  Reading catalog.ts\nand more' })], 7_000)[0]).toMatchObject({ activity: 'Reading catalog.ts', activeAt: 7_000 })
  // the label only repeats the description: the earlier activity stays, and that is no movement
  expect(merge(before, [listed({ label: same })], 7_000)).toEqual(before)
  expect(merge(before, [listed({ label: same, status: 'waiting' })], 7_000)[0]?.activity).toBe('Bash: Run the test suite')
  for (const label of [same, 'Reading catalog.ts']) {
    expect(merge(before, [listed({ label, status: 'completed', taskStatus: 'completed' })], 7_000)[0]?.activity).toBe('')
  }
})

test('an end in the status wins, then an end of the task; idle and waiting read as waiting, the rest as running', async () => {
  for (const end of ['completed', 'failed', 'killed'] as const) {
    expect(statusOf(listed({ status: end, taskStatus: 'running' }))).toBe(end)
    // a subagent that ended its turn stays in the list as idle, its task over
    for (const status of ['idle', 'waiting', 'running', 'pending'] as const) expect(statusOf(listed({ status, taskStatus: end }))).toBe(end)
  }
  expect(statusOf(listed({ status: 'failed', taskStatus: 'completed' }))).toBe('failed')
  for (const taskStatus of ['pending', 'running', 'paused'] as const) {
    expect(statusOf(listed({ status: 'waiting', taskStatus }))).toBe('waiting')
    expect(statusOf(listed({ status: 'idle', taskStatus }))).toBe('waiting')
    expect(statusOf(listed({ status: 'pending', taskStatus }))).toBe('running')
    expect(statusOf(listed({ status: 'running', taskStatus }))).toBe('running')
  }
  expect([fed(), fed({ status: 'waiting' })].every(isLive)).toBe(true)
  expect([ended(), ended({ status: 'failed' }), ended({ status: 'killed' })].some(isLive)).toBe(false)
})

test('an agent new to the list is taken in with its figures', async () => {
  expect(merge([], [listed()], 5_000)).toEqual([fed()])
  // a label that only repeats the description says nothing
  expect(merge([], [listed({ label: listed().description })], 5_000)[0]?.activity).toBe('')
  // the effort its last request carried goes before the one set for it; none at all reads as null
  expect(merge([], [listed({ lastRequest: { at: 4_000, model: 'claude-opus-5-6', effort: 'medium' } })], 5_000)[0]?.effort).toBe('medium')
  expect(merge([], [listed({ effort: undefined })], 5_000)[0]?.effort).toBe(null)
  expect(merge([], [listed({ model: undefined })], 5_000)[0]?.model).toBe(null)
})

test('activeAt moves with the figures and stays while they stand still', async () => {
  const first = merge([], [listed()], 5_000)
  expect(merge(first, [listed()], 7_000)[0]?.activeAt).toBe(5_000)
  expect(merge(first, [listed({ tokenCount: 90_000 })], 7_000)[0]).toMatchObject({ activeAt: 7_000, tokens: 90_000 })
  expect(merge(first, [listed({ label: 'Reading catalog.ts' })], 7_000)[0]).toMatchObject({ activeAt: 7_000, activity: 'Reading catalog.ts' })
  expect(merge(first, [listed({ status: 'waiting' })], 7_000)[0]).toMatchObject({ activeAt: 7_000, status: 'waiting' })
  // a count that reads 0 again keeps the last one, and is no movement
  expect(merge(first, [listed({ tokenCount: 0 })], 7_000)[0]).toMatchObject({ activeAt: 5_000, tokens: 84_200 })
})

test('an agent that ends gets its end once and stays after the engine drops it', async () => {
  const running = merge([], [listed()], 5_000)
  const done = listed({ status: 'completed', taskStatus: 'completed' })
  const first = merge(running, [done], 9_000)
  expect(first[0]).toMatchObject({ status: 'completed', endedAt: 9_000, activity: '' })
  const second = merge(first, [done], 11_000)
  expect(second[0]?.endedAt).toBe(9_000)
  expect(merge(second, [], 60_000)).toEqual(second)
})

test('a live agent missing from the list has completed; a workflow agent is never in the list', async () => {
  expect(merge([fed()], [], 7_000)[0]).toMatchObject({ status: 'completed', endedAt: 7_000, activity: '', tokens: 84_200 })
  const workflow = fed({ source: 'workflow', type: 'workflow' })
  expect(merge([workflow], [], 7_000)).toEqual([workflow])
})

test('a resumed agent runs again without an end, its last result kept, and ends anew', async () => {
  const again = merge([ended({ result: 'Done.' })], [listed()], 20_000)
  expect(again.length).toBe(1)
  expect(again[0]).toMatchObject({ status: 'running', endedAt: null, result: 'Done.', activeAt: 20_000 })
  const over = merge(again, [listed({ status: 'idle', taskStatus: 'completed' })], 30_000)
  expect(over[0]).toMatchObject({ status: 'completed', endedAt: 30_000, result: 'Done.', activity: '' })
})

test('an agent first met finished ended at its last request, never before its start', async () => {
  const done = { status: 'idle', taskStatus: 'completed' } as const
  const request = (at: number) => ({ at, model: 'claude-opus-5-6' })
  expect(merge([], [listed({ ...done, lastRequest: request(4_000) })], 50_000)[0]).toMatchObject({ status: 'completed', endedAt: 4_000 })
  expect(merge([], [listed({ ...done, lastRequest: request(500) })], 50_000)[0]?.endedAt).toBe(1_000)
  expect(merge([], [listed(done)], 50_000)[0]?.endedAt).toBe(50_000)
  // seen running before: the reading that saw the end, whatever its last request says
  expect(merge([fed()], [listed({ ...done, lastRequest: request(4_000) })], 50_000)[0]?.endedAt).toBe(50_000)
})

test('the agents stand by their start and the latest are kept, up to the limit', async () => {
  const old = Array.from({ length: KEEP }, (_, i) => ended({ id: `old${i}`, startedAt: 2_000 + i })).reverse()
  const agents = merge(old, [listed({ startTime: 9_000 })], 20_000)
  expect(agents.length).toBe(KEEP)
  expect(agents[0]?.id).toBe('old1')
  expect(agents[KEEP - 1]?.id).toBe('a1')
  // one that started before all of them is the one left out
  expect(merge(old, [listed({ startTime: 1_000 })], 20_000).some(a => a.id === 'a1')).toBe(false)
})

/** One more finished agent than the feed keeps, all still in the engine's list. */
const tooMany = (startOf: (i: number) => number): AgentInfo[] =>
  Array.from({ length: KEEP + 1 }, (_, i) => listed({ id: `a${i}`, status: 'idle', taskStatus: 'completed', startTime: startOf(i) }))

test('more listed agents than the limit read the same at every reading', async () => {
  const list = tooMany(i => 1_000 + i)
  const first = merge([], list, 10_000)
  const second = merge(first, list, 12_000)
  expect(second).toEqual(first)
  expect(merge(second, list, 14_000)).toEqual(first)
})

test('more listed agents than the limit read the same also when they started together', async () => {
  const list = tooMany(() => 1_000)
  const first = merge([], list, 10_000)
  const second = merge(first, list, 12_000)
  // the ids first: a whole-list difference would fill the screen
  expect(second[KEEP - 1]?.id).toBe(first[KEEP - 1]?.id)
  expect(second).toEqual(first)
})

test('read back from the file: what ran and is listed no more was cut off', async () => {
  const [kept, cut, finished] = settle([fed(), fed({ id: 'a2' }), ended({ id: 'a3' })], new Set(['a1']))
  expect(kept).toEqual(fed())
  // it ended when it last moved, not when the file was read
  expect(cut).toEqual(fed({ id: 'a2', status: 'killed', endedAt: 5_000, activity: '' }))
  expect(finished).toEqual(ended({ id: 'a3' }))
})

test('the latest answer heard is the result, on a live agent too; an empty or missing one changes nothing', async () => {
  const answers = new Map([
    ['a1', 'Done.'],
    ['a4', ''],
  ])
  expect(withAnswers([ended()], answers)[0]?.result).toBe('Done.')
  expect(withAnswers([ended({ result: 'First.' })], answers)[0]?.result).toBe('Done.')
  expect(withAnswers([fed()], answers)).toEqual([fed({ result: 'Done.' })])
  const others = [ended({ id: 'a3', result: 'Third.' }), ended({ id: 'a4', result: 'Fourth.' }), ended({ id: 'a4' })]
  expect(withAnswers(others, answers)).toEqual(others)
})

test('the feed file and the stop folder sit under the config dir, with or without its trailing separator', async () => {
  for (const dir of ['C:\\Users\\tester\\.claude', 'C:\\Users\\tester\\.claude\\', 'C:\\Users\\tester\\.claude/']) {
    expect(feedPath(dir, HOST)).toBe(`C:\\Users\\tester\\.claude\\subagents-feed\\${HOST}.json`)
    expect(stopFolder(dir, HOST)).toBe(`C:\\Users\\tester\\.claude\\subagents-feed\\stop\\${HOST}`)
  }
})

test('the feed file carries the session and its agents, and reads back', async () => {
  const agents = [fed({ costUsd: 0.42 }), ended({ id: 'a2', result: 'Done.' })]
  const text = feedJson({ id: 'abc', hostId: HOST, cwd: 'C:\\Work' }, agents, 10_000)
  expect(JSON.parse(text)).toEqual({ sessionId: 'abc', hostSessionId: HOST, cwd: 'C:\\Work', at: 10_000, agents })
  expect(parseFeed(text)).toEqual(agents)
  expect(JSON.parse(feedJson({ id: 'abc', hostId: null, cwd: '' }, [], 0))).toMatchObject({ hostSessionId: null, agents: [] })
})

test('junk reads back as no agents, and a junk item is passed over', async () => {
  for (const text of ['', '{', 'null', '7', '[]', '{}', '{"agents":{}}']) expect(parseFeed(text)).toEqual([])
  const { startedAt: _, ...noStart } = fed({ id: 'a2' })
  expect(parseFeed(JSON.stringify({ agents: [null, 7, 'a', {}, noStart, fed()] }))).toEqual([fed()])
})

test('the file is written at once for a new shape, at intervals for figures, and on a beat while an agent runs', async () => {
  const at = 100_000
  const write = (agents: readonly FeedAgent[]) => ({ shape: shapeOf(agents), body: JSON.stringify(agents), at })

  // a session that never ran a subagent writes no file
  expect(isDue(null, [], at)).toBe(false)
  expect(isDue(null, [fed()], at)).toBe(true)

  // appears, changes status, gets its result: at once
  const written = write([fed()])
  expect(isDue(written, [fed(), fed({ id: 'a2' })], at)).toBe(true)
  expect(isDue(written, [fed({ status: 'waiting' })], at)).toBe(true)
  expect(isDue(write([ended()]), [ended({ result: 'Done.' })], at)).toBe(true)

  // moving figures
  const moved = [fed({ tokens: 90_000, activeAt: 101_000 })]
  expect(isDue(written, moved, at + FIGURES_MS - 1)).toBe(false)
  expect(isDue(written, moved, at + FIGURES_MS)).toBe(true)

  // nothing moved: the beat, and only while an agent runs
  expect(isDue(written, [fed()], at + BEAT_MS - 1)).toBe(false)
  expect(isDue(written, [fed()], at + BEAT_MS)).toBe(true)
  expect(isDue(write([ended()]), [ended()], at + 100 * BEAT_MS)).toBe(false)
})

test('the command line names the counts and the file', async () => {
  expect(describeFeed('C:\\f.json', [fed(), fed({ id: 'a2', status: 'waiting' }), ended({ id: 'a3' })])).toBe(
    'subagents-feed: 2 running, 1 finished; file C:\\f.json',
  )
  expect(describeFeed(null, [])).toBe('subagents-feed: session not learned yet.')
})

test('a workflow agent that ends while the file is being written still gets its end published', async ($, on) => {
  const clock = mock.clock(on, { now: Date.now() })
  mock.env(on, { USERPROFILE: 'C:\\Users\\tester' })
  const written: string[] = []
  let entered = () => {}
  let release = () => {}
  const isWriting = new Promise<void>(resolve => {
    entered = resolve
  })
  const isReleased = new Promise<void>(resolve => {
    release = resolve
  })
  on('command.register', async (_$, e) => ({ value: { command: e.name } }))
  on('session.id', async () => ({ value: 'sess-1' }))
  on('session.cwd', async () => ({ value: 'C:\\Work' }))
  on('session.start', async (_$, e) => ({ cwd: e.cwd }))
  on('agent.list', async () => ({ value: [] }))
  on('agent.spawn', async () => ({ model: 'claude-opus-5-6', agentId: 'w1' }))
  on('turn.complete', async (_$, e) => ({ text: e.answer }))
  on('fs.exists', async () => ({ value: false }))
  on('fs.write', async (_$, e) => {
    entered()
    await isReleased
    written.push(e.text)
    return { value: undefined }
  })

  await $.session.start({ cwd: 'C:\\Work', surface: 'desktop', isInteractive: true })
  await clock.settle()
  await $.agent.spawn({
    tool_use_id: 't1',
    prompt: 'Probe the reader',
    description: 'Probe',
    subagentType: 'general-purpose',
    provider: { plugin: 'subagents-feed', tier: 'user' },
    parentModel: 'claude-opus-5-6',
    background: true,
    fork: false,
    workflow: { runId: 'r1', agentIndex: 0 },
  })
  await isWriting
  await $.turn.complete({ agentId: 'w1', turnId: 't1', reason: 'answer', answer: 'Done.', durationMs: 1, isAborted: false })
  release()
  await clock.advance(4_000)

  expect(written.map(text => parseFeed(text).map(a => [a.id, a.status, a.result]))).toEqual([
    [['w1', 'running', '']],
    [['w1', 'completed', 'Done.']],
  ])
})

test('a resumed agent whose next turn ends without an answer keeps its earlier result', async ($, on) => {
  const clock = mock.clock(on, { now: 10_000 })
  mock.env(on, { USERPROFILE: 'C:\\Users\\tester' })
  let inList = listed()
  let last = ''
  on('command.register', async (_$, e) => ({ value: { command: e.name } }))
  on('session.id', async () => ({ value: 'sess-1' }))
  on('session.cwd', async () => ({ value: 'C:\\Work' }))
  on('session.start', async (_$, e) => ({ cwd: e.cwd }))
  on('agent.list', async () => ({ value: [inList] }))
  on('turn.complete', async (_$, e) => ({ text: e.answer }))
  on('fs.exists', async () => ({ value: false }))
  on('fs.write', async (_$, e) => {
    last = e.text
    return { value: undefined }
  })
  const published = () => parseFeed(last).map(a => [a.id, a.status, a.result])

  await $.session.start({ cwd: 'C:\\Work', surface: 'desktop', isInteractive: true })
  await clock.advance(4_000)
  expect(published()).toEqual([['a1', 'running', '']])

  await $.turn.complete({ agentId: 'a1', turnId: 't1', reason: 'answer', answer: 'Done.', durationMs: 1, isAborted: false })
  inList = listed({ status: 'idle', taskStatus: 'completed' })
  await clock.advance(4_000)
  expect(published()).toEqual([['a1', 'completed', 'Done.']])

  inList = listed()
  await clock.advance(4_000)
  expect(published()).toEqual([['a1', 'running', 'Done.']])

  await $.turn.complete({ agentId: 'a1', turnId: 't2', reason: 'aborted', answer: '', durationMs: 1, isAborted: true })
  inList = listed({ status: 'killed', taskStatus: 'killed' })
  await clock.advance(4_000)
  expect(published()).toEqual([['a1', 'killed', 'Done.']])
})
