# External Wallets (WAL)

2026-11-06 · @Brian · **Estado:** Fase 1 hecha (2026-12-06/07). Fase 2 redefinida el 2026-12-09 (transferencias, sin P&L). Review final del 2026-12-11: faltan H14–H16.

> Formato: `_template.md`. Niveles: 1 Negocio → 2 Producto → 3 Tech → 4 Estado. As-built de la Fase 1: `../features/external-wallets.md`.

---

## 1 · Negocio

- **Problema:** la crypto en self-custody (MetaMask: ETH, BTC, SOL) no tenía valor en Babylon. Su historial (Binance → Kraken → MetaMask) no se puede reconstruir: la cadena nunca dice cuánto EUR se pagó en un exchange.
- **Por qué ahora:** Fase 1 (hecha): sin el valor de las wallets, los % ignoraban ~€2.800. Fase 2: hoy una transferencia Revolut X → MetaMask se cuenta dos veces (sigue en Revolut X en Babylon y además aparece en la wallet).
- **Resultado esperado:** `get_portfolio` muestra, para cada moneda, la cantidad y el valor reales de MetaMask, y una transferencia Revolut X → MetaMask mueve la crypto sin duplicarla.
- **North star:** "one place for all my holdings across brokers".
- **Entra:** wallets por dirección y cadena (ETH, BTC, SOL y sus tokens, como LINK), cantidad y valor en vivo, transferencias entre Revolut X y las wallets en los dos sentidos. **No entra:** P&L o costo de MetaMask, reconstruir el historial, sync programado, otras cadenas, moneda configurable por usuario (va con Multi-currency).
- **Prioridad:** Fase 1 alta (hecha). Fase 2 media: hace falta antes de la primera transferencia Revolut X → MetaMask.

**Gate → ¿vale la pena?** Sí (2026-11-06)

---

## 2 · Producto

### Qué trae la Fase 2, en corto

1. **Transferencias Revolut X → MetaMask sin duplicar.** El envío sale de Revolut X en Babylon. MetaMask lo sigue mostrando desde la cadena, como hoy.
2. **Vuelta MetaMask → Revolut X con "costo pendiente".** Lo que llega a Revolut X cuenta en cantidad, valor y %, pero ese lote no tiene P&L hasta que le cargues el costo a mano. Es lo que hacen Coinbase, Koinly y CoinTracker.
3. **Nada más.** MetaMask sigue sin P&L ni costo: solo cantidad y valor. Sin descuadre, porque no hay ledger de MetaMask contra el que comparar.

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Wallet | Una dirección en una cadena (ETH, BTC o SOL). MetaMask agrupa 3. Una wallet de hardware sería otra |
| Cadena | El saldo real en la blockchain: la fuente de cantidad y valor de una wallet |
| Ledger | Las transacciones registradas en Babylon. Revolut X y Trade Republic lo tienen; MetaMask no |
| Transferencia | Mover crypto entre lugares propios. No es compra ni venta |
| Costo pendiente | Lote cuyas unidades se conocen pero su costo no. Cuenta para cantidad y valor, no para invertido ni P&L |

### Reglas de negocio

**Fase 1 (hecha)**

1. **R1 · Valor en vivo.** Valor = saldo on-chain × precio en EUR, calculado en cada pedido; no se guarda nada más que la dirección.
2. **R2 · Fusión en el portfolio.** El valor de cada wallet se suma a la posición `{X}-EUR` (cantidad y valor). Invertido y P&L no cambian: las wallets no tienen costo.
3. **R3 · Base de asignación** = brokers + wallets + cash.
4. **R4 · Falla aislada.** Si una cadena no responde, esa wallet queda `Unavailable` y `get_portfolio` marca `Partial`; el resto no cambia.

**Fase 2**

5. **R5 · Transferencia a una wallet propia.** Un `send` de Revolut X a una dirección registrada con `add_wallet` saca esas unidades de Revolut X: consume sus lotes FIFO, sin P&L realizado. Su costo sale de Babylon junto con las unidades; MetaMask no lo hereda.
6. **R6 · Comisión de red.** Si la comisión se paga en la misma crypto, también sale de Revolut X, sin P&L.
7. **R7 · Destino desconocido.** Si un `send` va a una dirección que no está registrada, Babylon arma la propuesta completa con la dirección y la cadena que trae el `send` ("vi un envío de 4 LINK a 0x… en Ethereum, ¿la integro como tu wallet?"). El usuario solo dice sí o no. Con un sí, la registra y aplica R5. Con un no, el envío queda fuera de Babylon y no se vuelve a proponer. Si el `send` no trae la dirección (H10), se la pide. Hasta la respuesta, nada cambia y las unidades siguen en Revolut X. Babylon nunca agrega ni quita una wallet sin confirmación.
8. **R8 · MetaMask sin P&L.** La cantidad y el valor siguen saliendo de la cadena (R1, R2). Babylon no inventa un costo para MetaMask.
9. **R9 · Vuelta con costo pendiente.** Un `receive` en Revolut X desde una dirección registrada entra como lote con costo pendiente: cuenta en cantidad, valor y %, y queda fuera de invertido y P&L. Babylon nunca le pone un costo por su cuenta (ni el precio del momento).
10. **R10 · Cargar el costo.** El usuario puede cargar el costo de un lote pendiente cuando lo tenga. Desde ahí el lote cuenta como cualquier otro.
11. **R11 · Venta de un lote pendiente.** Si se vende antes de tener costo, esa venta queda con P&L realizado pendiente, no en 0. Se completa al cargar el costo.
12. **R12 · Aviso.** `get_portfolio` indica qué posiciones tienen lotes con costo pendiente.
13. **R13 · Tokens.** Una wallet lee todas las monedas que Babylon sigue y que pueden llegarle, no solo la nativa de su cadena: por ejemplo LINK (ERC-20) en una wallet de Ethereum. Así una transferencia de un token no hace desaparecer las unidades.

### Contrato con los clientes

| Tool | Fase 1 (hoy) | Fase 2 |
| --- | --- | --- |
| `add_wallet` | Registra dirección + cadena | Sin cambios |
| `get_wallet_value` | Cantidad y valor por wallet | Incluye tokens (R13) |
| `get_portfolio` | Valor de wallets fusionado, sin costo | Deja de duplicar lo transferido; marca las posiciones con lotes de costo pendiente |
| `import_revolut_x_transactions` | `send`/`receive` → `errors` | `send` a wallet propia → salida; destino nuevo → propone la wallet para confirmar (R7); `receive` desde wallet registrada → lote con costo pendiente |
| `set_pending_cost` (nueva) | — | Recibe la transacción de `receive` y su costo en EUR (H18) |
| `remove_wallet` (nueva) | — | Deja de seguir una wallet, con confirmación (H13) |
| `get_transactions` | — | Aparecen las transferencias, y las de costo pendiente se marcan |

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| 1 · Valor (hecha) | R1–R4 | `get_portfolio` muestra el valor en vivo de las 3 wallets, sin transacciones |
| 2 · Transferencias | R5–R13 | Después de una transferencia real en cada sentido (incluido un token), el total de esa moneda en `get_portfolio` coincide con Revolut X + cadena, sin duplicar ni perder unidades |

### Criterios de aceptación

_Fixtures sintéticos (repo público)._

Fase 1 (verificados en vivo el 2026-12-06/07)
- [x] **AC-WAL-1** · `get_portfolio` suma el valor de las 3 wallets a BTC-EUR, ETH-EUR y SOL-EUR, sin transacciones. *(R1, R2)*
- [x] **AC-WAL-2** · La base de asignación incluye las wallets; invertido y P&L no. *(R2, R3)*
- [x] **AC-WAL-3** · Con la cadena de SOL caída, `Partial = true` y el resto igual. *(R4)*

Fase 2
- [ ] **AC-WAL-4** · Revolut X tiene 0,02 BTC con costo €1.000 y la wallet BTC tiene 0,01 en la cadena. Se envían 0,01 BTC a la wallet con comisión de 0,0001 BTC → Revolut X queda con 0,0099 BTC y costo €495, la cadena muestra 0,02 BTC, BTC-EUR suma 0,0299 BTC, y el P&L realizado es 0. *(R5, R6, R8)*
- [ ] **AC-WAL-5** · Un `send` de 0,5 ETH a una dirección no registrada no cambia nada y el import devuelve la propuesta con dirección y cadena (Ethereum). Con un sí, se registra y se comporta como AC-WAL-4. Con un no, nada cambia y reimportar no la vuelve a proponer. *(R7)*
- [ ] **AC-WAL-6** · Reimportar la misma transferencia no la aplica dos veces. *(R5)*
- [ ] **AC-WAL-7** · Revolut X tiene 0,01 BTC con costo €500 y recibe 0,005 BTC desde la wallet registrada, con BTC a €80.000 → Revolut X muestra 0,015 BTC, valor €1.200, invertido €500 y P&L calculado solo sobre los 0,01 con costo; la posición queda marcada con costo pendiente. *(R9, R12)*
- [ ] **AC-WAL-8** · Se carga €300 como costo de esos 0,005 BTC → invertido €800, sin marca de pendiente. *(R10)*
- [ ] **AC-WAL-9** · Si se venden 0,015 BTC antes de cargar el costo, la parte de los 0,005 queda con P&L realizado pendiente, no en 0. *(R11)*
- [ ] **AC-WAL-10** · Revolut X tiene 10 LINK y la wallet de Ethereum tiene 0 LINK. Se envían 4 LINK a la wallet → Revolut X queda con 6 LINK, la cadena muestra 4 LINK y LINK-EUR suma 10. *(R5, R13)*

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
| 2026-12-09 | Vuelta MetaMask → Revolut X con costo pendiente, cargable a mano | Así lo resuelven Coinbase, Koinly y CoinTracker; el precio del momento inventaría ganancias o pérdidas (H7) |
| 2026-12-11 | Destino desconocido: Babylon propone la wallet ya armada y el usuario confirma con un sí o no | Seamless (el usuario no escribe nada) pero siempre en control: nunca se agrega ni quita una wallet sin confirmación (Brian) |
| 2026-12-11 | Los tokens entran en la Fase 2 | Si no, una transferencia de LINK o HYPE desaparece de Babylon (H9) |

### Hallazgos de la review (2026-12-09)

- **H1 · La migración del plan ya no aplica.** ✓ Resuelto: se quita (no hay transacciones crypto viejas).
- **H2 · ¿MetaMask como broker?** ✓ Resuelto: no. MetaMask es una wallet, no un broker. Como no lleva costo, la transferencia solo saca unidades de Revolut X (R5).
- **H3 · Costo de apertura.** ✓ Descartado: no hay apertura (MetaMask sin P&L).
- **H4 · Valor desde la cadena o el ledger.** ✓ Resuelto: desde la cadena (MetaMask no tiene ledger).
- **H5 · Una tool o dos.** ✓ Resuelto: sin descuadre no hace falta tool nueva; `get_wallet_value` queda igual.
- **H6 · Tokens fuera.** ✓ Revertido el 2026-12-11: los tokens entran (R13, ver H9).
- **H7 · El camino de vuelta (MetaMask → Revolut X).** ✓ Resuelto: entra con costo pendiente y el usuario puede cargarlo (R9–R12). El precio del momento se descartó: mover entre wallets propias no cambia el costo.
- **H8 · Moneda del valor.** Hoy el valor es en EUR. Que cada usuario elija su moneda va con Multi-currency, no acá.
- **H9 · Tokens enviados a MetaMask (LINK, HYPE).** ✓ Resuelto 2026-12-11 (Brian): Babylon tiene que integrarlos, no dejarlos en errores. La wallet lee los tokens (R13) y un destino desconocido se propone ya armado para confirmar (R7).
- **H10 · ¿El `send` trae la dirección de destino?** R5 depende de comparar el destino con las wallets registradas. Todavía no hay ningún `send` real para ver el detalle del conector. Si no la trae, el import pregunta al usuario si fue a una wallet suya. Lo verifica el agente en Tech con la documentación del conector.
- **H12 · ¿Por qué red manda Revolut X el HYPE?** HYPE no es un token de Ethereum: vive en Hyperliquid (HyperCore o HyperEVM). Leer su saldo depende de la red que use Revolut X para los retiros. Lo verifica el agente en Tech; LINK (ERC-20 en Ethereum) usa el mismo RPC que hoy.
- **H13 · Quitar una wallet.** El usuario tiene que poder dejar de seguir una wallet. Hoy no existe `remove_wallet`: entra en el contrato de la Fase 2, siempre con confirmación.
- **H11 · Desfase de tiempo.** Entre que se importa el envío y que la cadena lo confirma puede haber minutos de diferencia (doble conteo o faltante temporal). Se acepta: se corrige solo en el próximo `get_portfolio`.

### Review final (2026-12-11)

- **H14 · El "no" de R7.** Si el usuario dice que la dirección no es suya (le pagó a alguien, la mandó a otro exchange), las unidades igual salieron de Revolut X. Con "nada cambia", Babylon mostraría para siempre crypto que ya no está. Propuesta: con un no, el envío sale de Revolut X como salida externa (consume FIFO) y se informa. ⚑ Decide Brian: ¿con P&L realizado a precio de mercado (en España, regalar o pagar con crypto tributa como venta) o sin P&L?
- **H15 · `receive` desde una dirección desconocida.** R9 solo cubre lo que llega desde una wallet registrada. Lo que llega de otro lado (otro exchange, un tercero) hoy va a `errors`, y Babylon muestra menos de lo que hay en Revolut X. Propuesta: entra igual como lote con costo pendiente y se informa. ⚑ Confirmar.
- **H16 · HYPE y "otras cadenas".** El alcance dice que no entran otras cadenas, pero leer HYPE en una wallet probablemente exige Hyperliquid (H12). ⚑ Confirmar que Hyperliquid entra si Tech confirma que es la red.
- **H17 · ¿Dónde vive el "no"?** Para no volver a proponer una dirección rechazada (R7), Babylon tiene que guardarla. Tech lo resuelve (por ejemplo, la wallet guardada como "ignorada").
- **H18 · Cargar el costo de qué.** R10 dice "lote", pero el usuario no ve lotes. Propuesta: el costo se carga por transacción de `receive` (la que `get_transactions` marca como pendiente). Tool: `set_pending_cost(transactionId, costEur)`.
- **H19 · Envío revertido.** Revolut X puede revertir un `send`; el import ya borra lo revertido, así que las unidades vuelven a Revolut X. Tech agrega un test.
- **H20 · IRPF.** Las ventas con P&L pendiente (R11) dejan incompleto el cálculo fiscal de ese año. La feature IRPF tiene que avisar cuando haya pendientes.

**Gate → Definition of Ready:** pendiente de H14–H16 (H10, H12, H17 y H19 son de Tech).

---

## 3 · Tech

**Fase 1 (as-built):** `../features/external-wallets.md`. `ExternalWallet` (`external_wallets`, único por `(UserId, Address, Chain)`), clientes `EthereumRpcBalanceClient` / `BlockstreamBalanceClient` / `SolanaRpcBalanceClient` detrás de `IChainBalanceClient`, `YahooCryptoPriceClient`, `ExternalWalletService`, fusión en `PortfolioService.GetPortfolio`. 460/462 tests.

**Fase 2:** pendiente del agente. Insumos (no son decisiones):
- `TransactionType.Transfer` (salida): consume lotes FIFO del broker de origen sin calcular P&L; `TotalAmount` = 0. No toca cash (Revolut X no tiene cash, ver `revolut-x-import.md` R9).
- `RevolutXTransactionParser`: el `send` necesita la dirección de destino del detalle del conector para matchear contra `ExternalWallet`. Verificar que `revx_get_transaction` la trae; si no, abrir un hallazgo nuevo.
- Dedupe con el mismo `ImportFingerprint` que el resto de Revolut X.
- Costo pendiente: un lote con costo nulo (no 0). `PortfolioCalculator` lo excluye de invertido y P&L pero lo cuenta en unidades; una venta que lo consume deja el P&L realizado nulo para esa parte. El `RealizedPnlBackfillJob` puede completarlo al cargar el costo.

**Gate → Tech aprobada** (pendiente)

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| 1 · Valor | Hecha 2026-12-06; fusión en portfolio 2026-12-07 | `e206235`, `98d77b6` |
| 2 · Transferencias | Producto (H14–H16) | — |
