/** One subagent of the session as the feed carries it, running or finished. */
export type FeedAgent = {
  /** The engine's id of the agent, as `$.agent.list()` and `turn.complete` carry it; the name of a stop request. */
  id: string
  /** The task's title: the call's description up to its first " | ". */
  title: string
  /** The call's whole description, as given. */
  description: string
  /** The agent type (`opus56-high`, `Explore`, ...); `workflow` for a workflow script's agent. */
  type: string
  /** `workflow` agents are in no `$.agent.list()`: the feed follows them by events alone, and cannot stop them. */
  source: 'list' | 'workflow'
  model: string | null
  effort: string | null
  status: 'running' | 'waiting' | 'completed' | 'failed' | 'killed'
  /** When it started, milliseconds since the epoch. */
  startedAt: number
  /** When the feed saw it end; null while it runs. */
  endedAt: number | null
  /** When its figures (tokens, activity, status) last moved: a running agent that stays put is quiet. */
  activeAt: number
  tokens: number
  /** The engine's own estimate in US dollars; null where it keeps none. */
  costUsd: number | null
  /** What it is doing now: the engine's progress summary where it keeps one, else its latest tool call in a few words; empty when unknown or ended. */
  activity: string
  /** The first telling line of its latest answer; empty until it has answered once, and kept while it runs again. */
  result: string
}

/**
 * The feed file's JSON: what the mod publishes to
 * `<config dir>\subagents-feed\<host session id, else session id>.json`, and what the Claude Code
 * Plus subagents window reads, one file per session.
 */
export type PublishedFeed = {
  /** The engine's session id (the transcript's name); a new one after /clear, /resume or /branch. */
  sessionId: string
  /**
   * The desktop app's id of the session (`local_<uuid>`, `CLAUDE_CODE_HOST_SESSION_ID`): the
   * file's name, fixed for the session's life; null in a session the desktop app did not start.
   */
  hostSessionId: string | null
  /** The session's working folder. */
  cwd: string
  /** When the file was written; it keeps moving while an agent runs, so a stale one means the session is gone. */
  at: number
  agents: FeedAgent[]
}
