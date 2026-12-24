// То, чего нет в браузерной версии: бинокль и подсказки под новые правила выходов.
// Вызывается из export-data.mjs перед записью data.json, исходные таблицы не меняет.
export function extend(d) {
  d.CATS = { ...d.CATS, optic: 'Оптика' };
  d.ITEMS = {
    ...d.ITEMS,
    binoc_1: { id: 'binoc_1', base: 'binoc', cat: 'optic', slot: 'weapon', tier: 1, name: 'Бинокль БПЦ 8×30', w: 2, h: 1, stack: 1, weight: 0.6, price: 2800, desc: 'Загорск, 1979 год. На левом окуляре трещина, к утру она зарастает.' },
  };
  const luba = d.TRADERS.luba;
  d.TRADERS = { ...d.TRADERS, luba: { ...luba, role: 'расходники: аптечки, еда, бинокль', buys: [...luba.buys, 'optic'], stock: [...luba.stock, ['binoc_1', 1]] } };
  d.TIPS = [
    'Окна «без рюкзака» и «без брони» открыты с начала рейда. Остальные откроются через пять минут.',
    'Бинокль занимает слот оружия. Достаньте его, и камера поднимется, как со снайперской винтовкой.',
    ...d.TIPS.slice(1).map((t) => t.replace(' Клавиша 3.', '')),
  ];
  return d;
}
