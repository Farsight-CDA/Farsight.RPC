# EVM subscription failover

Design notes for moving WebSocket subscriptions between the endpoints of a `FallbackEvmRpcTransport`. **Not implemented.**
Today every subscription stays on the transport's first endpoint that supports subscriptions, while ordinary requests fail over and skip a WebSocket endpoint while it reconnects.

## Why it is deferred

In production, almost every WebSocket connection loss recovered within seconds by reconnecting to the same endpoint. Over several days and chains, only a handful of drops still showed interrupted subscriptions at the next 30 s metrics scrape.
Failover would not shorten those gaps, because reinstalling on a backup also takes a reconnect and a resubscribe. It only helps when an endpoint stays down for minutes.

A gap costs latency, not correctness, for consumers that treat `SubscriptionResumed` as a possible gap. EtherSharp reinstalls the subscriptions after a reconnect, and the consumer polls once and drops logs it has already handled.

Revisit when subscriptions stay interrupted for minutes. Useful queries:

```promql
# Connection losses: 1-minute windows with interruptions, per chain
sum by (chain) (count_over_time((sum by (chain) (increase(ethersharp_wss_subscription_interruptions_total[1m])) > 0)[30d:1m]))

# 30 s scrapes that saw interrupted subscriptions, per chain
sum by (chain) (count_over_time((max by (chain) (ethersharp_wss_subscriptions{status="interrupted"}) > 0)[30d:30s]))

# Alert candidate: subscriptions interrupted for longer than 2 minutes
max by (chain) (ethersharp_wss_subscriptions{status="interrupted"}) > 0   # for: 2m
```

`ethersharp_wss_subscription_interruptions_total` counts per subscription, so one connection loss on a chain with 30 subscriptions adds 30.

## EtherSharp behaviour the design relies on

- **Events:** `WssJsonRpcTransport` raises `OnConnectionEstablished` for the first connection before `InitializeAsync` returns. After that it alternates `OnConnectionLost` and `OnConnectionEstablished`, so each endpoint's connection state can be tracked from events alone. It retries a reconnect every 3 s, and a connection attempt times out after the transport's request timeout.
- **Reinstalls:** `SubscriptionsManager` reinstalls interrupted subscriptions only when the transport raises `OnConnectionEstablished`. Each reinstall is a normal `eth_subscribe` through `IRPCTransport.SendRpcRequestAsync`, so the transport alone decides which endpoint it reaches.
  - A subscription that was live for at least 1 minute is reinstalled immediately; otherwise with backoff from 1 s to 60 s.
  - A failed reinstall is retried with backoff for as long as the transport reports the connection as up.
- **Connection lost:** `OnConnectionLost` marks active subscriptions interrupted (reason `ConnectionLost`) and clears EtherSharp's tables. It never sends `eth_unsubscribe`, because it assumes the node-side subscriptions died with the connection.
- **Unknown IDs:** a message for an unknown subscription ID is buffered while an install is running. Otherwise EtherSharp sends `eth_unsubscribe(id)` through the transport and ignores a "not found" error.

## Design

The transport keeps one **active subscription endpoint**, initially the first endpoint that supports subscriptions.
`FallbackRpcEndpoint` already tracks whether its transport is connected, from the transport's own events. The rules below also need to know how long each endpoint has been connected or disconnected.

- **Routing:** `eth_subscribe` and `eth_unsubscribe` go to the active endpoint.
- **Events:** the transport subscribes to the events of every subscription-capable endpoint. It forwards `OnConnectionLost`, `OnConnectionEstablished` and subscription messages only from the active endpoint.
  - The message path costs one reference comparison.
  - Forwarding messages from other endpoints would be harmful: EtherSharp treats their IDs as unknown and sends `eth_unsubscribe` for them to the active endpoint.
- **Switching rules:** events from the active endpoint are forwarded immediately, and a once-per-second check applies the rules. A periodic check is simpler than timers that each have to be cancelled, and is precise enough.
  1. If the active endpoint reconnects, the transport forwards that; nothing moves.
  2. **Failover:** if the active endpoint has been disconnected for about 10 s, the first connected endpoint in dashboard order becomes active, and the transport raises `OnConnectionEstablished`. EtherSharp then reinstalls there. If none is connected, the first one to connect becomes active. 10 s covers an immediate reconnect plus a couple of EtherSharp's 3 s retries, and stays well below the connection timeout.
  3. **Fail-back:** if an endpoint earlier in dashboard order has been connected for about 5 minutes and is not in a request cooldown, it becomes active.
     - The transport raises a fake `OnConnectionLost` with a clear message, such as "Moving subscriptions back to the preferred endpoint", switches, and raises `OnConnectionEstablished`. The gap is about one `eth_subscribe` round trip.
     - EtherSharp counts it as a `ConnectionLost` interruption, so the transport should log each switch at Information level to tell the two apart.
  4. **Startup:** `InitializeAsync` does not wait for subscriptions. If the first subscription-capable endpoint does not connect within the failover delay, rule 2 moves subscriptions to one that did.
- **Locking:** state changes and the events they raise happen under one lock, so "lost" always comes before "established", even when endpoints report concurrently. This can't deadlock: EtherSharp's handlers only take their own lock and start tasks.
- **Leftover cleanup:** after a fail-back, the old endpoint's connection is still open and its subscriptions keep sending.
  - When a message arrives from an endpoint that is not active, the transport sends `eth_unsubscribe` for that ID to that same endpoint.
  - This also covers an `eth_subscribe` that was in flight to the old endpoint during the switch.
  - A leftover that never receives a message stays until that connection drops, which only costs a subscription slot at the provider.

The values are rough suggestions, to be settled together with the transport's request timeout and cooldown. The change would be roughly 80 lines in `FallbackEvmRpcTransport`.

### Rejected alternatives

- **Sticky failover without fail-back:** subscriptions would stay on the backup until it drops, even though the preferred endpoint is first in dashboard order for a reason.
- **Passing other endpoints' messages to EtherSharp's unknown-ID cleanup:** its `eth_unsubscribe` would reach the active endpoint, not the one that owns the ID.
- **Tracking every subscription ID and unsubscribing eagerly on a switch:** this needs more code and has more races, such as a subscribe in flight during the switch, for little gain over lazy cleanup.
- **Gapless fail-back (subscribe on the new endpoint before dropping the old):** the transport would have to duplicate subscriptions and translate IDs, essentially reimplementing `SubscriptionsManager`. That isn't worth it to save one round trip that a consumer polling on resume already covers.
- **Building streams from head tracking instead of forwarding subscriptions,** as eRPC does: this gives a stream independent of any upstream, but needs far more requests and delivers later than native push.

### Not covered

- **A node that stays connected but stops delivering:** detecting it needs a staleness check, for example no new heads for some time or too many blocks behind other endpoints, as Chainlink does.

## Prior art

| Project | Subscriptions with several upstreams |
|---|---|
| [viem](https://github.com/wevm/viem/blob/main/src/actions/public/internal/watchTransport.ts) `fallback` transport | Always uses the first WebSocket member of the fallback; no subscription failover. |
| [Alloy](https://github.com/alloy-rs/alloy/blob/main/crates/transport/src/layers/fallback.rs) | `FallbackLayer` handles requests only. Its [pub/sub service](https://github.com/alloy-rs/alloy/blob/main/crates/pubsub/src/service.rs) reconnects to the same endpoint and reissues subscriptions, mapping stable local IDs to new server IDs. |
| [Chainlink MultiNode](https://github.com/smartcontractkit/chainlink-framework/blob/main/multinode/multi_node.go) | Closest to this design, see below. |
| [eRPC](https://github.com/erpc/erpc/blob/main/docs/pages/operation/websocket.mdx) | Doesn't forward subscriptions. It builds `newHeads` from its own chain tracker across upstreams, and `logs` by reading each block's receipts against the filter. When it can't continue, it closes the client connection so the client knows logs may be missing. |
| [web3-proxy](https://github.com/llamanodes/web3-proxy/blob/main/web3_proxy/src/app/ws.rs) | Serves `newHeads` from its consensus head across all backends, plus pending transactions. No `logs` subscriptions. |

Chainlink MultiNode in more detail:

- **Switching:** one active node; it switches only when that node is no longer healthy. On a switch it unsubscribes everything on the old node (`UnsubscribeAllExceptAliveLoop`), and consumers resubscribe through MultiNode, which routes them to the new node.
- **Fail-back:** a periodic lease check (`LeaseDuration`) switches back to the best node by selection mode, for example the lowest priority number. It is off by default for EVM chains; the docs recommend more than 5 minutes and warn that under 1 minute switches too aggressively.
- **Cleanup:** eager, because its RPC client already records every subscription it opens (`RegisterSub`, `UnsubscribeAllExcept`).
- **Health:** besides the connection, a node is unhealthy after no new heads for `NoNewHeadsThreshold` (3 minutes by default), or when it is more than `SyncThreshold` blocks behind the best node.
