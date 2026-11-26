(() => {
    const text = (node) => node?.textContent.trim() || '';
    const ip = (node) => {
        const link = node?.querySelector('a.ip-link');
        const value = link?.dataset.realText || text(node?.querySelector('.ip-mask-target')) || text(link);
        return /^[0-9a-f:.]+$/i.test(value) && /[.:]/.test(value) ? value : '';
    };
    const rows = (id) => Object.fromEntries(Array.from(document.querySelectorAll('#' + id + ' .risk-row'), row =>
        [text(row.querySelector('.risk-label')), row.querySelector('.risk-value')]));
    const check = (id, label) => {
        const fields = rows(id);
        const tag = fields['状态']?.querySelector('.tag');
        const exit = fields[label];
        return {state: text(tag), ip: ip(exit), provider: text(fields['服务商']),
            regionCode: exit?.querySelector('img')?.alt || '', note: text(exit?.querySelector('.tag'))};
    };
    const hero = document.querySelector('#ipAddrClaude');
    const location = rows('propsContent');
    const regionCode = hero?.querySelector('img')?.alt || '';
    const country = /^[a-z]{2}$/i.test(regionCode) ? new Intl.DisplayNames('zh-CN',{type:'region'}).of(regionCode.toUpperCase()) : text(location['地区']);
    return {
        ip: ip(hero), regionCode, country, city: text(location['城市']),
        geo: text(document.querySelector('#ipGeoClaude .geo-text')),
        dns: check('dnsLeakContent', 'DNS 出口'), udp: check('udpLeakContent', 'UDP 出口')
    };
})()
