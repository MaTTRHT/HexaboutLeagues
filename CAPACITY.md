# Capacity

**Assumptions (per DAU/day):** 8 matches (given). Requests: 4 config, 8 result reports, 16 leaderboard = 28; +10% retries = 30.8. Peak hour 3×, marketing push another 3×. 30 min in app.

**Client load:** no polling; refresh on open, after a match, and manually (10 s cooldown). Retries back off 2 s → 5 min with jitter. Weekly reset (Mon 00:00 UTC): every concurrent user refetches once, jittered over 60 s.

**At 60k:** 60,000 × 30.8 / 86,400 = 21 rps average; ×9 = 192. Reset: 60,000 × 30/1,440 × 9 = 11,250 users / 60 s = 188. **Design peak: 380 rps.** DB connections = rps × hold time (10 ms; 50 ms slow): 4; **19 slow**. Pool 20 per API instance.

**Settlement:** 150k weekly players (2.5× DAU), 3,000 leagues, top 10 paid = 30k wallet calls at an assumed 50/s = 10 min.

| Monthly USD | 1k | 10k | 60k | 100k |
|---|---|---|---|---|
| Peak rps | 6 | 63 | 380 | 633 |
| DB connections, slow | <1 | 3 | 19 | 32 |
| API, load balancer | 24 | 60 | 96 | 138 |
| Postgres | 30 | 61 | 272 | 283 |
| Logs/monitoring (assumed) | 0 | 10 | 25 | 50 |
| Claude Pro | 20 | 20 | 20 | 20 |
| **Total** | **74** | **151** | **413** | **491** |

**Cost jump:** failover Postgres, one node ($30–61) to HA pair ($260 + storage). Bought before launch at 60k; below that we accept the single point of failure.

**Match server, not chosen:** 4,500 concurrent matches at push peak; at an assumed 100/vCPU, about $945 extra, breaking the $500 budget.

DigitalOcean list prices, checked 22 Dec 2026, before tax; existing wallet/auth and CI excluded. Server throughput is not load-tested.
