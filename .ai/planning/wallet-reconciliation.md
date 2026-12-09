# External Wallets (WAL)

2026-11-06 · @Brian · **Estado:** Fase 1 hecha (2026-12-06/07). Fase 2 en Borrador: falta decidir H2–H4 (ver "Hallazgos").

> Formato: `_template.md`. Niveles: 1 Negocio → 2 Producto → 3 Tech → 4 Estado. As-built de la Fase 1: `../features/external-wallets.md`.

---

## 1 · Negocio

- **Problema:** la crypto en self-custody (MetaMask: ETH, BTC, SOL) no tenía valor en Babylon. Su historial (Binance → Kraken → MetaMask, con transferencias y gas sin registrar) no se puede reconstruir: la cadena nunca dice cuánto EUR se pagó en un exchange.
- **Por qué ahora:** sin el valor de las wallets, los % y el rebalanceo estaban mal (~€2.800 invisibles). Eso lo resolvió la Fase 1. La Fase 2 hace falta para tener costo y P&L en crypto, y para mover crypto entre Revolut X y MetaMask sin perder el costo.
- **Resultado esperado:** Fase 1: `get_portfolio` muestra el valor real de las wallets. Fase 2: las posiciones de MetaMask tienen invertido y P&L, Babylon avisa si el ledger no cuadra con la cadena, y una transferencia Revolut X → MetaMask conserva el costo.
- **North star:** "one place for all my holdings across brokers": MetaMask es un custodio más.
- **Entra:** wallets por dirección y cadena (ETH, BTC, SOL nativos), valor en vivo, y en Fase 2 costo desde una apertura, transferencias entre custodios propios y aviso de descuadre. **No entra:** reconstruir el historial, tokens (LINK ERC-20, HYPE), sync programado, otras cadenas.
- **Prioridad:** Fase 1 alta (hecha). Fase 2 media: hoy nada de dinero depende de ella; se vuelve necesaria con la primera transferencia Revolut X → MetaMask.

**Gate → ¿vale la pena?** Sí (2026-11-06)

---

## 2 · Producto

### Qué trae la Fase 2, en corto

1. **Costo y P&L para la crypto de MetaMask.** Una compra de apertura por moneda (saldo de hoy × precio de hoy) es el punto de partida. Desde ahí, `get_portfolio` muestra invertido y P&L para MetaMask como para cualquier broker.
2. **Transferencias que conservan el costo.** Revolut X → MetaMask (o wallet → wallet) mueve los lotes con su costo, sin generar P&L. Es el `send` que el import de Revolut X hoy manda a `errors`.
3. **Aviso de descuadre.** Babylon compara el saldo en la cadena con las unidades del ledger. Si difieren más que el polvo, avisa; nunca corrige solo.

Lo que **no** trae: el Trim System (solo le da el costo que necesita), historial previo, tokens.

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Wallet | Una dirección en una cadena (ETH, BTC o SOL). MetaMask agrupa 3. Una wallet de hardware sería otra |
| Custodio | Dónde está la crypto: Revolut X o MetaMask. En Fase 2, MetaMask se trata como un broker más |
| Apertura | La compra inicial que fija el costo de lo que ya hay en la wallet, a precio del día |
| Transferencia | Mover crypto entre custodios propios. No es compra ni venta |
| Descuadre (drift) | Saldo en la cadena − unidades en el ledger |

### Reglas de negocio

**Fase 1 (hecha)**

1. **R1 · Valor en vivo.** Valor = saldo on-chain × precio en EUR, calculado en cada pedido; no se guarda nada más que la dirección.
2. **R2 · Fusión en el portfolio.** El valor de cada wallet se suma a la posición `{X}-EUR` (unidades y valor). Invertido y P&L no cambian: las wallets no tienen costo.
3. **R3 · Base de asignación** = brokers + wallets + cash.
4. **R4 · Falla aislada.** Si una cadena no responde, esa wallet queda `Unavailable` y `get_portfolio` marca `Partial`; el resto no cambia.

**Fase 2 (propuesta)**

5. **R5 · Apertura.** Una compra por moneda en el custodio MetaMask: unidades = saldo on-chain del día, precio = precio de mercado del día. Queda marcada como apertura.
6. **R6 · Valor y costo.** El valor sigue saliendo de la cadena (lo que realmente hay). El costo y el P&L salen del ledger de MetaMask. ⚑ Ver H2.
7. **R7 · Transferencia.** Entre custodios propios: los lotes salen FIFO del origen y entran al destino con su costo y fecha original. No realiza P&L.
8. **R8 · Comisión de red.** Si se paga en la misma crypto, reduce las unidades del lote más viejo transferido, sin P&L.
9. **R9 · Descuadre.** Tolerancia fija: ETH 0,0001 · BTC 0,00001 · SOL 0,001. Dentro de la tolerancia, `Match`; fuera, `Drift` con la diferencia. Babylon nunca crea una transacción para corregirlo: avisa y el usuario carga lo que falte.
10. **R10 · Revolut X `send`.** Un envío de Revolut X a una dirección registrada como wallet se importa como transferencia (R7). A una dirección desconocida sigue yendo a `errors`.

### Contrato con los clientes

| Tool | Fase 1 (hoy) | Fase 2 |
| --- | --- | --- |
| `add_wallet` | Registra dirección + cadena | Sin cambios |
| `get_wallet_value` | Valor por wallet | Suma unidades del ledger, descuadre y estado (`Match` / `Drift`). ⚑ Ver H5 |
| `get_portfolio` | Valor de wallets fusionado, sin costo | MetaMask aparece en `brokers` con invertido y P&L |
| `get_transactions` | — | Aparecen la apertura y las transferencias |
| `import_revolut_x_transactions` | `send` → `errors` | `send` a wallet registrada → transferencia |

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| 1 · Valor (hecha) | R1–R4 | `get_portfolio` muestra el valor en vivo de las 3 wallets, sin transacciones |
| 2a · Apertura y costo | R5, R6 | `get_portfolio` muestra invertido y P&L de MetaMask para ETH, BTC y SOL |
| 2b · Transferencias | R7, R8, R10 | Una transferencia Revolut X → MetaMask conserva el costo y no genera P&L |
| 2c · Descuadre | R9 | `get_wallet_value` informa `Match` / `Drift` por wallet |

### Criterios de aceptación

_Fixtures sintéticos (repo público)._

Fase 1 (verificados en vivo el 2026-12-06/07)
- [x] **AC-WAL-1** · `get_portfolio` suma el valor de las 3 wallets a BTC-EUR, ETH-EUR y SOL-EUR, sin transacciones. *(R1, R2)*
- [x] **AC-WAL-2** · La base de asignación incluye las wallets; invertido y P&L no. *(R2, R3)*
- [x] **AC-WAL-3** · Con la cadena de SOL caída, `Partial = true` y el resto igual. *(R4)*

Fase 2
- [ ] **AC-WAL-4** · Apertura con saldo 0,5 ETH y precio €3.000 → lote de 0,5 ETH con costo €1.500; ese día, P&L = 0. *(R5)*
- [ ] **AC-WAL-5** · Con la apertura de AC-WAL-4 y ETH a €3.300, `get_portfolio` muestra MetaMask con invertido €1.500, valor €1.650 y P&L +€150. *(R6)*
- [ ] **AC-WAL-6** · Revolut X tiene 0,02 BTC con costo €1.000. Se transfieren 0,01 BTC con comisión de red de 0,0001 BTC → Revolut X queda con 0,01 BTC y costo €500, MetaMask con 0,0099 BTC y costo €500, y el P&L realizado es 0. *(R7, R8)*
- [ ] **AC-WAL-7** · Cadena 1,00005 ETH y ledger 1 ETH → `Match`. Cadena 1,001 ETH → `Drift` +0,001, sin transacción nueva. *(R9)*
- [ ] **AC-WAL-8** · Un `send` de Revolut X a una dirección registrada se importa como transferencia; a una dirección desconocida va a `errors`. *(R10)*

### Decisiones

| Fecha | Decisión | Por qué |
| --- | --- | --- |
| 2026-11-06 | Dos fases: valor primero, costo después | El rebalanceo solo necesita valor y objetivo; el costo puede esperar |
| 2026-11-06 | Ledger hacia adelante desde una apertura; no reconstruir el historial | La cadena nunca tiene el precio en EUR de una compra en un exchange |
| 2026-11-06 | Rechazado: solo saldo para siempre | Sin costo no hay P&L ni Trim System |
| 2026-11-06 | El descuadre avisa; nunca corrige solo | Lo que falta (compra olvidada, airdrop, staking) lo carga el usuario |
| 2026-12-06 | Ethereum vía RPC público, no Etherscan | El free tier de Etherscan quedó deprecado |
| 2026-12-07 | Valor de wallets fusionado en `get_portfolio` | Sin eso, los % ignoraban ~€2.800 |

### Hallazgos de la review (2026-12-09)

- **H1 · La migración del plan ya no aplica.** El plan decía "borrar las transacciones viejas de crypto y cargar una apertura". Hoy BTC, ETH y SOL no tienen transacciones en Babylon (`get_portfolio` del 09/12: invertido 0, sin brokers). Queda solo la apertura.
- **H2 · El plan es anterior al concepto de broker.** Con FIFO por broker (Revolut X, R10), una transferencia no puede ser "neutra": tiene que sacar lotes de un custodio y ponerlos en otro. Propuesta: MetaMask como custodio en la misma lista de brokers. ⚑ Confirmar.
- **H3 · El costo de apertura no es el costo fiscal.** La apertura usa el precio de hoy, no lo que se pagó en Binance o Kraken. Sirve para P&L desde hoy y para el Trim System, pero no para el IRPF de las ventas de 2027. Propuesta: marcar la apertura para que el cálculo fiscal no la tome como costo real. ⚑ Confirmar, o cargar el costo histórico si lo tenés.
- **H4 · Valor desde la cadena o desde el ledger (R6).** Propuesta: el valor sale de la cadena (lo que hay de verdad) y el ledger solo pone el costo. El descuadre explica la diferencia. ⚑ Confirmar.
- **H5 · Una tool o dos.** El plan reemplazaba `get_wallet_value` por `get_wallet_reconciliation`. Propuesta (Rule 0): mantener `get_wallet_value` y sumarle el descuadre.
- **H6 · Tokens fuera.** MetaMask solo lee monedas nativas. LINK (ERC-20) o HYPE en MetaMask no se verían. Fuera de alcance hasta que haya un caso real.

**Gate → Definition of Ready:** pendiente de H2–H4.

---

## 3 · Tech

**Fase 1 (as-built):** `../features/external-wallets.md`. `ExternalWallet` (`external_wallets`, único por `(UserId, Address, Chain)`), clientes `EthereumRpcBalanceClient` / `BlockstreamBalanceClient` / `SolanaRpcBalanceClient` detrás de `IChainBalanceClient`, `YahooCryptoPriceClient`, `ExternalWalletService`, fusión en `PortfolioService.GetPortfolio`. 460/462 tests.

**Fase 2:** pendiente del agente. Insumos del plan original (no son decisiones):
- `TransactionType.Transfer`; `TotalAmount` = 0 para Transfer (hoy cae en el default con forma de Buy).
- Comisión de red: recorta unidades del lote más viejo, sin pasar por la venta FIFO.
- Con H2: `SupportedBrokers` suma `"MetaMask"`, y la transferencia es una salida de un broker y una entrada en otro que conserva costo y fecha.
- Efecto aceptado: los `PortfolioSnapshot` y el P&L realizado anteriores a la apertura no se recalculan.
- Riesgo: límites del RPC público de Solana (alternativa: proveedor con key, como Helius).

**Gate → Tech aprobada** (pendiente)

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| 1 · Valor | Hecha 2026-12-06; fusión en portfolio 2026-12-07 | `e206235`, `98d77b6` |
| 2a · Apertura y costo | Borrador (H2–H4) | — |
| 2b · Transferencias | Borrador | — |
| 2c · Descuadre | Borrador | — |
