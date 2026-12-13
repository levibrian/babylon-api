# Reglas del perfil (PRR)

2026-12-13 · @Brian · **Estado:** Borrador (Negocio aprobado, Producto con preguntas abiertas)

> Formato: `_template.md`. Extiende Profiling (as-built en `../features/profiling.md`).

---

## 1 · Negocio

- **Problema:** las reglas de inversión de Brian viven en prosa, dentro del markdown del perfil. El Babylon Book las necesita como datos para armar sus avisos (recortar, salir, DCA, colchón). Hoy Claude las extrae y las guarda aparte, en el store del Book. Esa copia se puede desincronizar del perfil y no sirve para otros usuarios.
- **Por qué ahora:** el Book ya usa esas reglas (el 13/12 apareció un aviso de desincronización) y va a ser una app aparte, que tiene que funcionar para cualquier usuario.
- **Resultado esperado:** al guardar el perfil, las reglas estructuradas se guardan en el mismo paso, y `get_profile` las devuelve junto al markdown. El Book las lee directo de Babylon y deja de usar su copia.
- **North star:** "tells me exactly what to buy and sell": las reglas que deciden compras y ventas pasan a ser datos de la API, no prosa. Es el primer paso de la decisión "Actionable rules" de `../decisions.md`.
- **Entra:** guardar y devolver reglas estructuradas con el perfil, validar su formato. **No entra:** que la API evalúe las reglas (calcular qué recorte dispara hoy), el plan DCA por activo (ver `../ideas.md`), editar una regla suelta sin pasar por el perfil.
- **Prioridad:** media. Es chica y destraba el Book para cualquier usuario.

**Gate → ¿vale la pena?** Sí (2026-12-13, Brian pidió sumarla al roadmap)

---

## 2 · Producto

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Perfil | El markdown que hoy guarda `save_profile`: estrategia, reglas y hechos del usuario |
| Regla | Una regla del perfil como dato: id, tipo, texto original y parámetros |
| Tipo | Qué clase de regla es. Accionables: `trim`, `exit`, `dca`, `capacity`, `runway`, `exclusion`, `allocation`. Informativas (solo texto): `screen`, `principle`, `process` |

Tipos que usa hoy el Book (schema 1):

| Tipo | Parámetros |
| --- | --- |
| `trim` | trigger, trimPct |
| `exit` | tickers, deadline, breakeven |
| `dca` | cls, monthly |
| `capacity` | monthly |
| `runway` | months |
| `exclusion` | keywords, soft |
| `allocation` | cls, pct |
| `screen`, `principle`, `process` | solo texto |

### Reglas de negocio (borrador)

1. **R1 · Un solo origen.** Las reglas se guardan con el perfil, en el mismo `save_profile`. No hay otro lugar donde vivan.
2. **R2 · Las extrae el LLM, las confirma el usuario.** Al guardar el perfil, el LLM arma las reglas desde el markdown y se las muestra al usuario junto con el perfil. Nada se guarda sin su OK (igual que hoy el perfil).
3. **R3 · La API valida el formato.** Cada regla tiene id, tipo y texto. Un tipo conocido con parámetros faltantes o inválidos rechaza el guardado entero, con un error que dice qué regla y qué campo.
4. **R4 · `get_profile` devuelve las reglas** junto al markdown y la fecha de actualización.
5. **R5 · Compatibilidad.** Las reglas son opcionales: un perfil guardado sin reglas sigue siendo válido, y `get_profile` devuelve la lista vacía.

### Contrato con los clientes

| Tool | Cambio |
| --- | --- |
| `save_profile` | Acepta `rules` opcional: lista de `{id, type, text, ...params}` |
| `get_profile` | Devuelve `rules` y `updatedAt` |

### Hallazgos de la review (2026-12-13)

- **H1 · `allocation` duplica los targets.** ⚑ `AllocationStrategy` es la única fuente de los pesos objetivo (`../decisions.md` → Targets). Si el perfil también guarda `allocation (cls, pct)`, hay dos fuentes y se van a desincronizar. Propuesta: `allocation` no entra como regla. El Book lee los pesos de `get_targets`, y por clase de activo cuando existan los objetivos en dos niveles (`../ideas.md`).
- **H2 · `dca` y el plan DCA.** ⚑ `dca (cls, monthly)` se pisa con la idea de guardar el plan DCA por activo en Babylon. Propuesta: `dca` queda como regla a nivel clase hasta que exista ese plan; después se revisa.
- **H3 · Tipo desconocido.** ⚑ Si el LLM manda un tipo que la API no conoce, ¿se rechaza o se guarda como informativo? Propuesta: se guarda como informativo (solo texto) y se avisa. Así no se pierde nada y el usuario sigue en control.
- **H4 · Ids estables.** Si el Book guarda algo por regla (por ejemplo, un aviso descartado), el id tiene que sobrevivir a un nuevo guardado del perfil. Propuesta: el LLM reusa el id de una regla que no cambió de sentido.
- **H5 · Evaluar las reglas.** Que la API calcule cuándo dispara una regla (por ejemplo, un `trim` a +50%) es el paso siguiente de "Actionable rules". Queda fuera de esta feature.

**Gate → Definition of Ready:** pendiente (H1–H4, faltan AC y fases).

---

## 3 · Tech

Pendiente del agente. Insumo: tamaño estimado chico (un campo JSON en `investor_profiles` y validación del schema por tipo).

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| 1 · Reglas en el perfil | Producto | — |
