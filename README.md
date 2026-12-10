# iDEAL/Wero Cutover Replay

**Planned · Design preview**

How do you roll out a new payment route for a merchant and still reconcile orders that were opened on the old one? This lab proposes a synthetic replay of a cutover, a late duplicate payment event, and a rollback.

![Planned cutover timeline. Order A opens on the legacy route. During cutover, B opens on the new route and A's late result is applied once. After rollback, C opens on the legacy route while B keeps its new-route reference.](cutover-timeline.svg)

## Proposed replay

| Phase | Event | Expected result |
| --- | --- | --- |
| Before cutover | Create order A with the merchant's legacy route enabled. | A stores its original route version and payment reference. |
| Cutover | Switch the merchant to the new route and create B. | B stores its new route version and reference. A's mapping is retained. |
| Late delivery | Deliver A's final payment event twice while the new route is enabled. | Both deliveries resolve through A's original mapping. The final state transition is applied once. |
| Rollback | Switch the merchant back to the legacy route and create C. | C takes the legacy route. Open order B is still traceable through its stored new-route mapping. |

The merchant flag selects the route at order creation. Reconciliation resolves the recorded order reference through the stored route version. The replay would compare this with routing by the current flag, which can send A's late event to the wrong adapter after cutover.

## Feedback

Use [GitHub Issues](https://github.com/pouriajamali/wero-merchant-cutover-lab/issues) for design questions, scenario suggestions, and documentation bugs. For a scenario suggestion, include the order of events and the expected outcome using synthetic examples. Keep sensitive details out of public issues.

## Context

The European Payments Initiative (EPI) described a phased rollout of Wero online payments for Dutch merchants beginning 26 October 2026. The proposed routing and event rules above are synthetic assumptions for this lab. [EPI rollout announcement](https://epicompany.eu/media-insights/epi-company-initiates-wero-roll-out-in-the-netherlands/)

Author and maintainer · [Pouria Jamali](https://github.com/pouriajamali)
