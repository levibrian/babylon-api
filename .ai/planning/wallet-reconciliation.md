# External Wallets (WAL)

2026-11-06 · @Brian · **Estado:** Fase 1 hecha (2026-12-06/07). Fase 2 redefinida el 2026-12-09 (transferencias, sin P&L): falta cerrar H7.

> Formato: `_template.md`. Niveles: 1 Negocio → 2 Producto → 3 Tech → 4 Estado. As-built de la Fase 1: `../features/external-wallets.md`.

---

## 1 · Negocio

- **Problema:** la crypto en self-custody (MetaMask: ETH, BTC, SOL) no tenía valor en Babylon. Su historial (Binance → Kraken → MetaMask) no se puede reconstruir: la cadena nunca dice cuánto EUR se pagó en un exchange.
- **Por qué ahora:** Fase 1 (hecha): sin el valor de las wallets, los % ignoraban ~€2.800. Fase 2: hoy una transferencia Revolut X → MetaMask se cuenta dos veces (sigue en Revolut X en Babylon y además aparece en la wallet).
- **Resultado esperado:** `get_portfolio` muestra, para cada moneda, la cantidad y el valor reales de MetaMask, y una transferencia Revolut X → MetaMask mueve la crypto sin duplicarla.
- **North star:** "one place for all my holdings across brokers".
- **Entra:** wallets por dirección y cadena (ETH, BTC, SOL nativos), cantidad y valor en vivo, transferencias desde Revolut X. **No entra:** P&L o costo de MetaMask, reconstruir el historial, tokens (LINK ERC-20, HYPE), sync programado, otras cadenas, moneda configurable por usuario (va con Multi-currency).
- **Prioridad:** Fase 1 alta (hecha). Fase 2 media: hace falta antes de la primera transferencia Revolut X → MetaMask.

**Gate → ¿vale la pena?** Sí (2026-11-06)

---

## 2 · Producto

### Qué trae la Fase 2, en corto

1. **Transferencias Revolut X → MetaMask sin duplicar.** El envío sale de Revolut X en Babylon. MetaMask lo sigue mostrando desde la cadena, como hoy.
2. **Nada más.** MetaMask sigue sin P&L ni costo: solo cantidad y valor. Sin descuadre, porque no hay ledger de MetaMask contra el que comparar.

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Wallet | Una dirección en una cadena (ETH, BTC o SOL). MetaMask agrupa 3. Una wallet de hardware sería otra |
| Cadena | El saldo real en la blockchain: la fuente de cantidad y valor de una wallet |
| Ledger | Las transacciones registradas en Babylon. Revolut X y Trade Republic lo tienen; MetaMask no |
| Transferencia | Mover crypto entre lugares propios. No es compra ni venta |

### Reglas de negocio

**Fase 1 (hecha)**

1. **R1 · Valor en vivo.** Valor = saldo on-chain × precio en EUR, calculado en cada pedido; no se guarda nada más que la dirección.
2. **R2 · Fusión en el portfolio.** El valor de cada wallet se suma a la posición `{X}-EUR` (cantidad y valor). Invertido y P&L no cambian: las wallets no tienen costo.
3. **R3 · Base de asignación** = brokers + wallets + cash.
4. **R4 · Falla aislada.** Si una cadena no responde, esa wallet queda `Unavailable` y `get_portfolio` marca `Partial`; el resto no cambia.

**Fase 2**

5. **R5 · Transferencia a una wallet propia.** Un `send` de Revolut X a una dirección registrada con `add_wallet` saca esas unidades de Revolut X: consume sus lotes FIFO, sin P&L realizado. Su costo sale de Babylon junto con las unidades; MetaMask no lo hereda.
6. **R6 · Comisión de red.** Si la comisión se paga en la misma crypto, también sale de Revolut X, sin P&L.
7. **R7 · Destino desconocido.** Un `send` a una dirección que no está registrada sigue yendo a `errors`, con el aviso de registrar la wallet primero.
8. **R8 · MetaMask sin P&L.** La cantidad y el valor siguen saliendo de la cadena (R1, R2). Babylon no inventa un costo para MetaMask.

### Contrato con los clientes

| Tool | Fase 1 (hoy) | Fase 2 |
| --- | --- | --- |
| `add_wallet` | Registra dirección + cadena | Sin cambios |
| `get_wallet_value` | Cantidad y valor por wallet | Sin cambios |
| `get_portfolio` | Valor de wallets fusionado, sin costo | Sin cambios de forma; deja de duplicar lo transferido |
| `import_revolut_x_transactions` | `send` → `errors` | `send` a wallet registrada → transferencia de salida |
| `get_transactions` | — | Aparece la transferencia de salida de Revolut X |

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| 1 · Valor (hecha) | R1–R4 | `get_portfolio` muestra el valor en vivo de las 3 wallets, sin transacciones |
| 2 · Transferencias | R5–R8 | Después de una transferencia real Revolut X → MetaMask, el total de esa moneda en `get_portfolio` coincide con Revolut X + cadena, sin duplicar |

### Criterios de aceptación

_Fixtures sintéticos (repo público)._

Fase 1 (verificados en vivo el 2026-12-06/07)
- [x] **AC-WAL-1** · `get_portfolio` suma el valor de las 3 wallets a BTC-EUR, ETH-EUR y SOL-EUR, sin transacciones. *(R1, R2)*
- [x] **AC-WAL-2** · La base de asignación incluye las wallets; invertido y P&L no. *(R2, R3)*
- [x] **AC-WAL-3** · Con la cadena de SOL caída, `Partial = true` y el resto igual. *(R4)*

Fase 2
- [ ] **AC-WAL-4** · Revolut X tiene 0,02 BTC con costo €1.000 y la wallet BTC tiene 0,01 en la cadena. Se envían 0,01 BTC a la wallet con comisión de 0,0001 BTC → Revolut X queda con 0,0099 BTC y costo €495, la cadena muestra 0,02 BTC, BTC-EUR suma 0,0299 BTC, y el P&L realizado es 0. *(R5, R6, R8)*
- [ ] **AC-WAL-5** · Un `send` a una dirección no registrada va a `errors` y no cambia nada. *(R7)*
- [ ] **AC-WAL-6** · Reimportar la misma transferencia no la aplica dos veces. *(R5)*

### Decisiones

| Fecha | Decisión | Por qué |
| --- | --- | --- |
| 2026-11-06 | Dos fases: valor primero, lo demás después | El rebalanceo solo necesita valor y objetivo |
| 2026-11-06 | No reconstruir el historial | La cadena nunca tiene el precio en EUR de una compra en un exchange |
| 2026-12-06 | Ethereum vía RPC público, no Etherscan | El free tier de Etherscan quedó deprecado |
| 2026-12-07 | Valor de wallets fusionado en `get_portfolio` | Sin eso, los % ignoraban ~€2.800 |
| 2026-12-09 | Sin paso de "borrar transacciones viejas de crypto" | No hay ninguna en Babylon (H1) |
| 2026-12-09 | MetaMask sin P&L ni costo: solo cantidad y valor | Un costo de apertura a precio de hoy sería incorrecto y metería errores en los lotes (Brian) |
| 2026-12-09 | Fase 2 = transferencias Revolut X → MetaMask; fuera la apertura, el ledger de MetaMask y el descuadre | Sigue de la decisión anterior |
| 2026-12-09 | El costo de lo transferido sale de Babylon con las unidades | MetaMask no tiene dónde guardarlo sin ledger (H2) |

### Hallazgos de la review (2026-12-09)

- **H1 · La migración del plan ya no aplica.** ✓ Resuelto: se quita (no hay transacciones crypto viejas).
- **H2 · ¿MetaMask como broker?** ✓ Resuelto: no. MetaMask es una wallet, no un broker. Como no lleva costo, la transferencia solo saca unidades de Revolut X (R5).
- **H3 · Costo de apertura.** ✓ Descartado: no hay apertura (MetaMask sin P&L).
- **H4 · Valor desde la cadena o el ledger.** ✓ Resuelto: desde la cadena (MetaMask no tiene ledger).
- **H5 · Una tool o dos.** ✓ Resuelto: sin descuadre no hace falta tool nueva; `get_wallet_value` queda igual.
- **H6 · Tokens fuera.** MetaMask solo lee monedas nativas. LINK (ERC-20) o HYPE en MetaMask no se verían. Fuera de alcance hasta que haya un caso real.
- **H7 · El camino de vuelta (MetaMask → Revolut X).** Un `receive` en Revolut X desde tu wallet suma unidades a Revolut X sin un costo conocido. Propuesta: en v1 va a `errors` con aviso, como hoy. ⚑ Confirmar.
- **H8 · Moneda del valor.** Hoy el valor es en EUR. Que cada usuario elija su moneda va con Multi-currency, no acá.

**Gate → Definition of Ready:** pendiente de H7.

---

## 3 · Tech

**Fase 1 (as-built):** `../features/external-wallets.md`. `ExternalWallet` (`external_wallets`, único por `(UserId, Address, Chain)`), clientes `EthereumRpcBalanceClient` / `BlockstreamBalanceClient` / `SolanaRpcBalanceClient` detrás de `IChainBalanceClient`, `YahooCryptoPriceClient`, `ExternalWalletService`, fusión en `PortfolioService.GetPortfolio`. 460/462 tests.

**Fase 2:** pendiente del agente. Insumos (no son decisiones):
- `TransactionType.Transfer` (salida): consume lotes FIFO del broker de origen sin calcular P&L; `TotalAmount` = 0. No toca cash (Revolut X no tiene cash, ver `revolut-x-import.md` R9).
- `RevolutXTransactionParser`: el `send` necesita la dirección de destino del detalle del conector para matchear contra `ExternalWallet`. Verificar que `revx_get_transaction` la trae; si no, abrir un hallazgo nuevo.
- Dedupe con el mismo `ImportFingerprint` que el resto de Revolut X.

**Gate → Tech aprobada** (pendiente)

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| 1 · Valor | Hecha 2026-12-06; fusión en portfolio 2026-12-07 | `e206235`, `98d77b6` |
| 2 · Transferencias | Borrador (H7) | — |
