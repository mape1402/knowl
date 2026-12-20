/** Provides the same deterministic catalog order to grid and card presentations. */
(function (root, factory) {
    const ordering = factory();
    if (typeof module === 'object' && module.exports) module.exports = ordering;
    else root.KnOwlCatalogOrder = ordering;
})(typeof window === 'undefined' ? globalThis : window, function () {
    const names = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
    const version = value => /^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$/.exec(value);
    const numeric = (left, right) => BigInt(left || '0') < BigInt(right || '0') ? -1 : BigInt(left || '0') > BigInt(right || '0') ? 1 : 0;
    const identifier = (left, right) => {
        const a = /^\d+$/.test(left), b = /^\d+$/.test(right);
        if (a && b) return numeric(left, right);
        if (a !== b) return a ? -1 : 1;
        return left < right ? -1 : left > right ? 1 : 0;
    };
    const compareVersions = (left, right) => {
        const a = version(left), b = version(right);
        if (!a || !b) return names.compare(left, right);
        for (let index = 1; index <= 3; index++) {
            const result = numeric(a[index], b[index]);
            if (result) return result;
        }
        if (!a[4] || !b[4]) return a[4] ? -1 : b[4] ? 1 : 0;
        const x = a[4].split('.'), y = b[4].split('.');
        for (let index = 0; index < Math.max(x.length, y.length); index++) {
            if (x[index] === undefined || y[index] === undefined) return x[index] === undefined ? -1 : 1;
            const result = identifier(x[index], y[index]);
            if (result) return result;
        }
        return 0;
    };
    /** Returns a new ordered sequence; version catalogs always put drafts and highest versions first. */
    const orderRows = (rows, field, descending) => [...rows].sort((left, right) => {
        const a = left.values[field] || '', b = right.values[field] || '';
        if (field === 'Version') {
            const draftA = !a || a === 'Draft', draftB = !b || b === 'Draft';
            if (draftA !== draftB) return draftA ? -1 : 1;
            const result = compareVersions(a, b);
            if (result) return -result;
            const created = names.compare(left.values.Created || '', right.values.Created || '');
            if (created) return -created;
        } else {
            const result = names.compare(a, b);
            if (result) return (descending ? -1 : 1) * result;
        }
        return left.ordinal - right.ordinal;
    });
    return Object.freeze({ orderRows });
});
