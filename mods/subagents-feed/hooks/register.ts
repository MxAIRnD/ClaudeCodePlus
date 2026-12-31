// subagents-feed: this session's subagents, running and finished, published
// for the Claude Code Plus subagents window.
//
// The mod draws nothing. Every two seconds it reads $.agent.list() and keeps
// its own copy of what it saw, since the engine drops a finished agent's task
// after a while. A workflow script's agents are in no list: agent.spawn,
// turn.step and turn.complete tell about them. turn.step also tells what
// every agent is doing (its latest tool call), where the engine keeps no
// progress summary, and turn.complete its answer. The copy is written to
// <CLAUDE_CONFIG_DIR or ~/.claude>/subagents-feed/<session>.json, where the
// Claude Code Plus window (ClaudeCodePlus.exe --button) reads every session's
// file and draws them in one column. The file is named as context-bar names
// its own: by the desktop app's id of the session
// (CLAUDE_CODE_HOST_SESSION_ID, local_<uuid>), which /clear, /resume and
// /branch keep, or by the engine's session id in a session the desktop did
// not start. A reload starts the module's variables over: the list is then
// read back from the file.
//
// Writes: at once when an agent appears, ends or changes status; at most
// every five seconds for moving figures; at least every fifteen seconds while
// an agent runs, so that the window can tell a session that is gone (its `at`
// stops moving). A session that never ran a subagent writes no file.
//
// Stop: the window asks by creating <folder>/stop/<session>/<agent id>; the
// mod calls TaskStop for each running agent named there and removes the name.
// `/subagents-feed` prints the counts and the file.

import type { AgentInfo, EngineInterface, Register } from 'claude-code'

import type { FeedAgent, PublishedFeed } from '../types'

const POLL_MS = 2000
/** Moving figures (tokens, activity) reach the file this often at most. */
export const FIGURES_MS = 5000
/** While an agent runs the file is written this often at least. */
export const BEAT_MS = 15000
/** The agents kept for one session, the latest ones. */
export const KEEP = 200
const FOLDER = 'subagents-feed'

// ---------- pure helpers (tested in tests/feed.test.ts) ----------

/** "Fix the tests | Opus 5.6 high | full" → "Fix the tests". */
export const titleOf = (description: string): string => description.split(' | ')[0]!.trim() || description.trim()

/** The first `length` UTF-16 units of a text. A cut through an emoji leaves half of it, which is no text: the half goes. */
const cut = (text: string, length: number): string => text.slice(0, length).replace(/[\uD800-\uDBFF]$/, '')

const firstLine = (text: string): string =>
  cut(
    (text.split('\n').find(line => line.trim() !== '') ?? '').trim().replace(/^#{1,6}\s+/, ''),
    300,
  )

/**
 * A tool call in a few words, for the line that says what an agent is doing:
 * the tool's name, then the call's own description (Bash and Agent calls carry
 * one), else its file's name, else its command, pattern, query, address or
 * prompt. "Bash: Run the test suite", "Read: FeedFile.cs", "Grep: lastFocusedAt".
 */
export const activityOf = (use: { name: string; input: unknown }): string => {
  const input = (use.input !== null && typeof use.input === 'object' ? use.input : {}) as Record<string, unknown>
  const text = (key: string): string => {
    const value = input[key]
    return typeof value === 'string' ? value : ''
  }
  const path = text('file_path') || text('notebook_path')
  const about =
    text('description') ||
    (path === '' ? '' : (path.split(/[\\/]/).pop() ?? path)) ||
    text('command') ||
    text('pattern') ||
    text('query') ||
    text('url') ||
    text('prompt')
  const said = firstLine(about)
  return cut(said === '' ? use.name : `${use.name}: ${said}`, 160)
}

/** The answer's first line that says something: a leading "model: ..." line, which some agent definitions ask for, is passed over. */
export const resultOf = (answer: string): string =>
  firstLine(answer.replace(/^\s*\**model\**:.*$/im, '')) || firstLine(answer)

export const isLive = (a: FeedAgent): boolean => a.status === 'running' || a.status === 'waiting'

const isOver = (word: string): word is 'completed' | 'failed' | 'killed' =>
  word === 'completed' || word === 'failed' || word === 'killed'

/**
 * Where an agent stands, for the feed. A subagent that ended its turn stays
 * in the engine's list as `idle` (it can be sent a message and go on), its
 * task `completed`: that is finished here. A teammate between turns is `idle`
 * with its task still `running`: that waits.
 */
export const statusOf = (a: AgentInfo): FeedAgent['status'] =>
  isOver(a.status)
    ? a.status
    : isOver(a.taskStatus)
      ? a.taskStatus
      : a.status === 'waiting' || a.status === 'idle'
        ? 'waiting'
        : 'running'

/**
 * The agents after one reading of the engine's list. An agent the list no
 * longer has keeps its last figures; one that ran and left the list has ended.
 * One met already finished (the mod loaded after it) ended about when its last
 * request went out. The latest KEEP by start are kept: a steady choice,
 * whatever order the readings met them in. A result stays once heard, also
 * while the agent runs again.
 */
export const merge = (old: readonly FeedAgent[], list: readonly AgentInfo[], now: number): FeedAgent[] => {
  const known = new Map(old.map(a => [a.id, a]))
  const listed = new Set<string>()
  for (const a of list) {
    listed.add(a.id)
    const was = known.get(a.id)
    const status = statusOf(a)
    const live = status === 'running' || status === 'waiting'
    const tokens = a.tokenCount > 0 ? a.tokenCount : (was?.tokens ?? 0)
    // The engine's progress summary where it keeps one; else what a step last said it does (turn.step).
    const activity = !live ? '' : a.label !== a.description ? firstLine(a.label) : (was?.activity ?? '')
    const moved = was === undefined || was.tokens !== tokens || was.activity !== activity || was.status !== status
    known.set(a.id, {
      id: a.id,
      title: titleOf(a.description),
      description: a.description,
      type: a.type,
      source: 'list',
      model: a.model ?? was?.model ?? null,
      effort: String(a.lastRequest?.effort ?? a.effort ?? was?.effort ?? '') || null,
      status,
      startedAt: a.startTime,
      endedAt: live
        ? null
        : was === undefined
          ? Math.max(a.startTime, a.lastRequest?.at ?? now)
          : (was.endedAt ?? now),
      activeAt: moved ? now : (was?.activeAt ?? now),
      tokens,
      costUsd: a.cost?.usd ?? was?.costUsd ?? null,
      activity,
      result: was?.result ?? '',
    })
  }
  const agents = [...known.values()].map(a =>
    a.source === 'list' && isLive(a) && !listed.has(a.id)
      ? { ...a, status: 'completed' as const, endedAt: now, activity: '' }
      : a,
  )
  // Agents that started together are told apart by id, so that the choice is steady for them too.
  return agents
    .sort((x, y) => x.startedAt - y.startedAt || (x.id < y.id ? -1 : x.id > y.id ? 1 : 0))
    .slice(-KEEP)
}

/**
 * The agents as read back from the file by a new load of the module: one that
 * ran when the file was written and that the engine no longer lists was cut
 * off with the process that ran it. A workflow's agent that is still alive
 * says so at its next step.
 */
export const settle = (agents: readonly FeedAgent[], listed: ReadonlySet<string>): FeedAgent[] =>
  agents.map(a =>
    isLive(a) && !listed.has(a.id) ? { ...a, status: 'killed' as const, endedAt: a.activeAt, activity: '' } : a,
  )

/** What the steps heard so far say the agents do, put on the running ones that have no activity yet. */
export const withDoings = (agents: readonly FeedAgent[], doings: ReadonlyMap<string, string>): FeedAgent[] =>
  agents.map(a => {
    const doing = doings.get(a.id)
    return isLive(a) && a.activity === '' && doing !== undefined && doing !== '' ? { ...a, activity: doing } : a
  })

/** The answers heard so far, put on their agents: the latest answer of each is its result. */
export const withAnswers = (agents: readonly FeedAgent[], answers: ReadonlyMap<string, string>): FeedAgent[] =>
  agents.map(a => {
    const answer = answers.get(a.id)
    return answer !== undefined && answer !== '' && a.result !== answer ? { ...a, result: answer } : a
  })

const root = (configDir: string): string => `${configDir.replace(/[\\/]+$/, '')}\\${FOLDER}`

/** The feed file: `<configDir>\subagents-feed\<name>.json`, the name being the host session id, else the engine's session id. */
export const feedPath = (configDir: string, name: string): string => `${root(configDir)}\\${name}.json`

/** Where the window leaves stop requests for the session `name`: one empty file per agent id. */
export const stopFolder = (configDir: string, name: string): string => `${root(configDir)}\\stop\\${name}`

/** The feed file's text: what the Claude Code Plus subagents window reads. */
export const feedJson = (
  session: { id: string; hostId: string | null; cwd: string },
  agents: readonly FeedAgent[],
  at: number,
): string => {
  const feed: PublishedFeed = { sessionId: session.id, hostSessionId: session.hostId, cwd: session.cwd, at, agents: [...agents] }
  return JSON.stringify(feed)
}

/** The agents of a feed file's text; none for anything that is not one. */
export const parseFeed = (text: string): FeedAgent[] => {
  try {
    const feed = JSON.parse(text) as Partial<PublishedFeed> | null
    const agents: unknown[] = feed !== null && typeof feed === 'object' && Array.isArray(feed.agents) ? feed.agents : []
    return agents.filter((a): a is FeedAgent => {
      const agent = a as Partial<FeedAgent> | null
      return (
        agent !== null &&
        typeof agent === 'object' &&
        typeof agent.id === 'string' &&
        typeof agent.title === 'string' &&
        typeof agent.status === 'string' &&
        typeof agent.startedAt === 'number' &&
        typeof agent.activeAt === 'number'
      )
    })
  } catch {
    return []
  }
}

/** What the file last carried, for the decision to write again. */
export type Written = { shape: string; body: string; at: number }

/** What a change of must reach the file at once: who is there, each one's status and result. */
export const shapeOf = (agents: readonly FeedAgent[]): string => JSON.stringify(agents.map(a => [a.id, a.status, a.result]))

/** Whether the file is written now: see the head of this module for the three rhythms. */
export const isDue = (written: Written | null, agents: readonly FeedAgent[], now: number): boolean => {
  if (written === null) return agents.length > 0
  if (shapeOf(agents) !== written.shape) return true
  const waited = now - written.at
  if (JSON.stringify(agents) !== written.body && waited >= FIGURES_MS) return true
  return agents.some(isLive) && waited >= BEAT_MS
}

/** One line for /subagents-feed. */
export const describeFeed = (file: string | null, agents: readonly FeedAgent[]): string =>
  file === null
    ? 'subagents-feed: session not learned yet.'
    : `subagents-feed: ${agents.filter(isLive).length} running, ${agents.filter(a => !isLive(a)).length} finished; file ${file}`

// ---------- the feed ----------

type SessionFacts = { id: string; hostId: string | null; cwd: string; file: string; stops: string }

/** The session's facts, learned at the first reading and again when the engine's id changes (/clear, /resume, /branch). */
let session: SessionFacts | null = null
/** The agents so far; null until they were read back from the file. */
let agents: FeedAgent[] | null = null
/** A workflow's agents heard before the first reading; that reading takes them in. */
const adopted: FeedAgent[] = []
/** The final answers heard at turn.complete, by agent id. */
const answers = new Map<string, string>()
/** What each agent's latest step with a tool call does (turn.step), by agent id. */
const doings = new Map<string, string>()
let written: Written | null = null
let isReading = false

async function learnSession($: EngineInterface): Promise<void> {
  try {
    const [id, cwd, host] = await Promise.all([$.session.id(), $.session.cwd(), $.env.get('CLAUDE_CODE_HOST_SESSION_ID')])
    const configDir =
      (await $.env.get('CLAUDE_CONFIG_DIR')) ||
      `${(await $.env.get('USERPROFILE')) ?? (await $.env.get('HOME')) ?? ''}\\.claude`
    const hostId = host ? host : null
    const name = hostId ?? id
    const file = feedPath(configDir, name)
    // Another file (a session the desktop did not start, after /clear): it gets the whole list at once.
    if (session !== null && session.file !== file) written = null
    session = { id, hostId, cwd, file, stops: stopFolder(configDir, name) }
  } catch {
    session = null
  }
}

/** The agents an earlier load of this module left in the file, settled against the engine's list. */
async function readBack($: EngineInterface, file: string, list: readonly AgentInfo[]): Promise<FeedAgent[]> {
  try {
    if (!(await $.fs.exists(file))) return []
    return settle(parseFeed(await $.fs.read(file)), new Set(list.map(a => a.id)))
  } catch {
    return []
  }
}

/** Serves the window's stop requests: TaskStop for each running agent named in the folder, and the name removed. */
async function serveStops($: EngineInterface, stops: string): Promise<void> {
  if (!(await $.fs.exists(stops).catch(() => false))) return
  const entries = await $.fs.list(stops).catch(() => [])
  for (const entry of entries) {
    const agent = agents?.find(a => a.id === entry.name)
    if (agent !== undefined && agent.source === 'list' && isLive(agent)) {
      await $.tool.call({ tool: 'TaskStop', task_id: agent.id }).catch(() => undefined)
    }
    await $.fs.remove(`${stops}\\${entry.name}`).catch(() => undefined)
  }
}

/** One reading: the engine's list into the agents, the stop requests served, the file written when due. */
async function tick($: EngineInterface): Promise<void> {
  if (isReading) return
  isReading = true
  try {
    const id = await $.session.id().catch(() => null)
    if (session === null || (id !== null && id !== session.id)) await learnSession($)
    if (session === null) return
    const [list, now] = await Promise.all([$.agent.list(), $.clock.now()])
    if (agents === null) {
      const back = await readBack($, session.file, list)
      const heard = adopted.splice(0)
      agents = [...back.filter(a => !heard.some(h => h.id === a.id)), ...heard]
    }
    agents = withAnswers(withDoings(merge(agents, list, now), doings), answers)
    await serveStops($, session.stops)
    if (!isDue(written, agents, now)) return
    // What is written is this array: a hook may put another in its place while the write runs,
    // and that one is not in the file yet.
    const going = agents
    const next: Written = { shape: shapeOf(going), body: JSON.stringify(going), at: now }
    await $.fs.write(session.file, feedJson(session, going, now))
    written = next
  } catch {
    // the next reading tries again
  } finally {
    isReading = false
  }
}

const patch = (id: string, change: (a: FeedAgent) => FeedAgent): void => {
  if (agents !== null) agents = agents.map(a => (a.id === id ? change(a) : a))
}

/** Takes in a workflow script's agent that has just started; such an agent is in no $.agent.list(). */
async function adopt($: EngineInterface, id: string, description: string, model: string | null): Promise<void> {
  const now = Date.now()
  const agent: FeedAgent = {
    id,
    title: titleOf(description),
    description,
    type: 'workflow',
    source: 'workflow',
    model,
    effort: null,
    status: 'running',
    startedAt: now,
    endedAt: null,
    activeAt: now,
    tokens: 0,
    costUsd: null,
    activity: '',
    result: '',
  }
  if (agents === null) adopted.push(agent)
  else agents = [...agents.filter(a => a.id !== id), agent].slice(-KEEP)
  await tick($)
}

// ---------- hooks ----------

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    await $.command.register({
      name: 'subagents-feed',
      description: 'Subagents feed: what this session publishes for the Claude Code Plus subagents window',
    })
    $.clock.every(POLL_MS, () => {
      void tick($)
    })
    const result = await next(e)
    void tick($)

    return result
  })

  on('command.run', { command: 'subagents-feed' }, async $ => {
    await tick($)

    return { text: describeFeed(session?.file ?? null, agents ?? []) }
  })

  // A workflow script's agent is in no $.agent.list(): its start is heard here.
  // Nothing the feed does here may fail the engine's own work: each hook keeps its errors.
  on('agent.spawn', async ($, e, next) => {
    const started = await next(e)
    const id = started.agentId
    if (e.workflow !== undefined && id !== undefined) {
      // The agent runs all the same if this fails; the feed then misses it.
      void adopt($, id, e.description || firstLine(e.prompt ?? ''), started.model ?? null).catch(() => undefined)
    }

    return started
  })

  // What an agent does now: the last tool call its step asked for. And the
  // tokens of a workflow's agent: its latest request's input and output; one
  // the file's read-back took for cut off is alive after all. The step itself
  // is passed on as it came.
  on('turn.step', async function* ($, e, next) {
    const step = yield* next(e)
    try {
      const id = e.agentId
      if (id !== undefined) {
        const now = Date.now()
        const use = step.toolUses[step.toolUses.length - 1]
        if (use !== undefined) {
          const doing = activityOf(use)
          doings.set(id, doing)
          patch(id, a => (isLive(a) ? { ...a, activity: doing, activeAt: now } : a))
        }
        const usage = step.usage
        if (usage && agents?.some(a => a.id === id && a.source === 'workflow')) {
          const tokens =
            usage.input_tokens +
            usage.output_tokens +
            (usage.cache_read_input_tokens ?? 0) +
            (usage.cache_creation_input_tokens ?? 0)
          patch(id, a =>
            a.status === 'killed'
              ? { ...a, tokens, activeAt: now, status: 'running', endedAt: null }
              : { ...a, tokens, activeAt: now },
          )
        }
      }
    } catch {
      // the figures wait for the next step
    }

    return step
  })

  // An agent's final answer, and for a workflow's agent its end.
  on('turn.complete', ($, e, next) => {
    try {
      const id = e.agentId
      if (id !== undefined) {
        const result = resultOf('answer' in e && typeof e.answer === 'string' ? e.answer : '')
        const now = Date.now()
        // A turn cut off without an answer says nothing new: the result heard before stays.
        if (result !== '') answers.set(id, result)
        // What it was doing belongs to the turn that is over.
        doings.delete(id)
        patch(id, a =>
          a.source === 'workflow'
            ? {
                ...a,
                status: e.reason === 'answer' ? 'completed' : e.reason === 'aborted' ? 'killed' : 'failed',
                endedAt: now,
                activeAt: now,
                activity: '',
                result: result || a.result,
              }
            : result === ''
              ? a
              : { ...a, result },
        )
        void tick($)
      }
    } catch {
      // the list still says how it ended
    }

    return next(e)
  })
}
