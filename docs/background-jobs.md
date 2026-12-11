# Background jobs

Jobs are Redis lists and a worker (`backend/worker`). The protocol is in [CONTRACT.md](../../../../CONTRACT.md). There is no second queue library.

- Enqueue from a service after the database write succeeds. Do not run long work inside the request.
- Add a task to the dictionary in `backend/worker/JobTasks.cs`. `ping` is the example.
- **A task must be safe to run twice.** A job is removed only once it has finished, so one that a dying worker held is run again.
- A task that fails is retried after 5, 25 and 125 seconds, then kept in `foxg:jobs:dead`. Look there when something did not happen: `redis-cli lrange foxg:jobs:dead 0 -1`.
- The worker's job consumer has **its own Redis connection**: its claim is a blocking `BLMOVE` and would hold a shared connection's socket for the whole timeout. The cache, the heartbeat and the readiness probe use the shared one.
- The worker writes a heartbeat key (`foxg:worker:heartbeat`, refreshed every 10 s, expiring after 35 s). `GET /api/v1/utils/ready` reports `worker: degraded` when it is missing.
- A job message may carry `request_id`, the id of the request that queued it. The worker puts it (and `job_id`) in the log scope of the job, so the request's log lines and the job's can be joined. Jobs from other FoxG backends have none, and the field is optional on the wire.
- `POST /api/v1/private/jobs/ping?message=hi` enqueues a ping (local only). A missing Redis returns 503.

The full profile starts Redis and the worker. Slim mode omits both. Production always includes the worker.
