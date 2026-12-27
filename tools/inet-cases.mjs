// Writes tests/shared/inet-cases.json, the datagrams of docs/spec/13-internet.md that both sides read.
//   node tools/inet-cases.mjs > tests/shared/inet-cases.json
// It is written from the RFCs and shares no code with the machine or the gateway.

const bytes = (text) => [...Buffer.from(text, 'latin1')];
const hex = (list) => Buffer.from(list).toString('hex');
const two = (n) => [n >> 8 & 255, n & 255];
const four = (n) => [n >>> 24, n >>> 16 & 255, n >>> 8 & 255, n & 255];
const address = (text) => text.split('.').map(Number);

function sum(list) {
    let n = 0;
    for (let i = 0; i < list.length; i += 2) n += list[i] * 256 + (list[i + 1] ?? 0);
    while (n > 65535) n = (n & 65535) + (n >>> 16);
    return 65535 - n;
}

function put(list, at, value) {
    [list[at], list[at + 1]] = two(value);
    return list;
}

function ip(from, to, protocol, body, o = {}) {
    const options = o.options ?? [];
    const head = [
        (o.version ?? 4) * 16 + (o.words ?? 5 + options.length / 4), o.tos ?? 0, ...two(o.total ?? 20 + options.length + body.length),
        ...two(o.id ?? 1), ...two(o.fragment ?? 0), o.ttl ?? 64, protocol, 0, 0, ...address(from), ...address(to), ...options,
    ];
    put(head, 10, o.sum ?? sum(head));
    return [...head, ...body];
}

const pseudo = (from, to, protocol, body) => [...address(from), ...address(to), 0, protocol, ...two(body.length), ...body];

function icmp(type, code, rest, data) {
    const all = [type, code, 0, 0, ...rest, ...data];
    return put(all, 2, sum(all));
}
const echo = (type, id, sequence, data) => icmp(type, 0, [...two(id), ...two(sequence)], data);

function udp(from, to, fromPort, toPort, data, o = {}) {
    const all = [...two(fromPort), ...two(toPort), ...two(o.length ?? 8 + data.length), 0, 0, ...data];
    if (!o.noSum) put(all, 6, sum(pseudo(from, to, 17, all)) || 65535);
    return all;
}

const FLAGS = { FIN: 1, SYN: 2, RST: 4, PSH: 8, ACK: 16, URG: 32 };
function tcp(from, to, t) {
    const options = t.options ?? (t.mss ? [2, 4, ...two(t.mss)] : []);
    const flags = t.flags.split(' ').reduce((n, f) => n + FLAGS[f], 0);
    const data = bytes(t.data ?? '');
    const all = [...two(t.fromPort), ...two(t.toPort), ...four(t.sequence), ...four(t.acknowledgement ?? 0), (t.words ?? 5 + options.length / 4) * 16, flags,
        ...two(t.window ?? 4288), 0, 0, 0, 0, ...options, ...data];
    return put(all, 16, sum(pseudo(from, to, 6, all)));
}

const good = [];
const dropped = [];
const ME = '10.18.0.1';
const PEER = '10.18.0.2';
const GATE = '10.18.0.254';
const FAR = '93.184.216.34';

function ok(name, from, to, protocol, body, what, o = {}) {
    good.push({ name, from, to, ttl: o.ttl ?? 64, id: o.id ?? 1, protocol, payload: hex(body), ...what, hex: hex([...ip(from, to, protocol, body, o), ...(o.behind ?? [])]) });
}
const drop = (name, why, list) => dropped.push({ name, why, hex: hex(list) });

// ---- ICMP
const abc = 'abcdefghijklmnopqrstuvwabcdefghi';
ok('echo request', PEER, ME, 1, echo(8, 513, 1, bytes(abc)), { icmp: { type: 8, code: 0, id: 513, sequence: 1, data: hex(bytes(abc)) } });
ok('echo reply', ME, PEER, 1, echo(0, 513, 1, bytes(abc)), { icmp: { type: 0, code: 0, id: 513, sequence: 1, data: hex(bytes(abc)) } });
ok('echo request without data', PEER, ME, 1, echo(8, 65535, 65535, []), { icmp: { type: 8, code: 0, id: 65535, sequence: 65535, data: '' } });
ok('echo request with an odd number of bytes', PEER, ME, 1, echo(8, 7, 2, bytes('odd')), { icmp: { type: 8, code: 0, id: 7, sequence: 2, data: hex(bytes('odd')) } });
const full = Array.from({ length: 548 }, (_, i) => i * 7 % 256);
ok('echo request of 576 bytes', PEER, ME, 1, echo(8, 7, 3, full), { icmp: { type: 8, code: 0, id: 7, sequence: 3, data: hex(full) } }, { id: 65535 });
const probe = ip(ME, FAR, 1, echo(8, 513, 9, bytes('probe')), { ttl: 3 });
ok('time exceeded', '192.0.2.77', ME, 1, icmp(11, 0, [0, 0, 0, 0], probe.slice(0, 28)),
    { icmp: { type: 11, code: 0, quoted: { protocol: 1, to: FAR, id: 513, sequence: 9 } } }, { ttl: 250 });
const lost = ip(ME, PEER, 17, udp(ME, PEER, 50000, 7, bytes('hello')));
ok('port unreachable', PEER, ME, 1, icmp(3, 3, [0, 0, 0, 0], lost.slice(0, 28)),
    { icmp: { type: 3, code: 3, quoted: { protocol: 17, to: PEER, fromPort: 50000, toPort: 7 } } });
ok('administratively prohibited', GATE, ME, 1, icmp(3, 13, [0, 0, 0, 0], lost.slice(0, 28)),
    { icmp: { type: 3, code: 13, quoted: { protocol: 17, to: PEER, fromPort: 50000, toPort: 7 } } });

// ---- UDP and DNS
const label = (name) => name.split('.').flatMap((part) => [part.length, ...bytes(part)]).concat(0);
const question = (name) => [...label(name), 0, 1, 0, 1];
const dns = (id, flags, counts, rest) => [...two(id), ...two(flags), ...counts.flatMap(two), ...rest];
const record = (name, type, ttl, data) => [...name, ...two(type), 0, 1, ...four(ttl), ...two(data.length), ...data];
const ask = dns(4660, 0x0100, [1, 0, 0, 0], question('example.org'));
const tell = dns(4660, 0x8180, [1, 1, 0, 0], [...question('example.org'), ...record([192, 12], 1, 300, address(FAR))]);
const refuse = dns(4660, 0x8185, [1, 0, 0, 0], question('example.org'));
const plain = (from, to, fromPort, toPort, data, more = {}) => ({ udp: { fromPort, toPort, data: hex(data) }, ...more });
ok('DNS question', ME, GATE, 17, udp(ME, GATE, 50001, 53, ask), plain(ME, GATE, 50001, 53, ask, { dns: { id: 4660, response: false, name: 'example.org' } }));
ok('DNS answer', GATE, ME, 17, udp(GATE, ME, 53, 50001, tell), plain(GATE, ME, 53, 50001, tell, { dns: { id: 4660, response: true, code: 0, name: 'example.org', address: FAR } }));
ok('DNS refused', GATE, ME, 17, udp(GATE, ME, 53, 50001, refuse), plain(GATE, ME, 53, 50001, refuse, { dns: { id: 4660, response: true, code: 5, name: 'example.org' } }));
ok('UDP without a check sum', PEER, ME, 17, udp(PEER, ME, 50002, 4000, bytes('no sum'), { noSum: true }), plain(PEER, ME, 50002, 4000, bytes('no sum')));
ok('UDP without data', PEER, ME, 17, udp(PEER, ME, 50002, 4000, []), plain(PEER, ME, 50002, 4000, []));
let zero = [0, 0];
zero = two(sum(pseudo(PEER, ME, 17, [...two(50002), ...two(4000), ...two(10), 0, 0, 0, 0])));
ok('UDP whose check sum comes out as 0 and is sent as 65535', PEER, ME, 17, udp(PEER, ME, 50002, 4000, zero), plain(PEER, ME, 50002, 4000, zero));
ok('UDP shorter than its datagram', PEER, ME, 17, (() => {
    const all = [...two(50002), ...two(4000), ...two(11), 0, 0, ...bytes('abc')];
    return [...put(all, 6, sum(pseudo(PEER, ME, 17, all))), 88, 89];
})(), plain(PEER, ME, 50002, 4000, bytes('abc')));

// ---- a whole TCP conversation: the client is ME, the server PEER. The client's numbers go over the end of 32 bits.
const C = 0xfffffff0;
const S = 1000000000;
function segment(name, client, t, o = {}) {
    const [from, to] = client ? [ME, PEER] : [PEER, ME];
    const all = { fromPort: client ? 50003 : 80, toPort: client ? 80 : 50003, window: 4288, ...t };
    ok(name, from, to, 6, tcp(from, to, all), { tcp: { fromPort: all.fromPort, toPort: all.toPort, sequence: all.sequence >>> 0, acknowledgement: all.acknowledgement ?? 0,
        flags: all.flags, window: all.window, mss: all.mss ?? 0, data: hex(bytes(all.data ?? '')) } }, o);
}
const get = 'GET / HTTP/1.0\r\n\r\n';
const page = 'HTTP/1.0 200 OK\r\n\r\nhello';
segment('TCP SYN', true, { flags: 'SYN', sequence: C, mss: 536 });
segment('TCP SYN ACK', false, { flags: 'SYN ACK', sequence: S, acknowledgement: C + 1, mss: 536 });
segment('TCP ACK', true, { flags: 'ACK', sequence: C + 1, acknowledgement: S + 1 });
segment('TCP data over the end of the numbers', true, { flags: 'PSH ACK', sequence: C + 1, acknowledgement: S + 1, data: get });
segment('TCP data back', false, { flags: 'PSH ACK', sequence: S + 1, acknowledgement: (C + 1 + get.length) % 2 ** 32, data: page });
segment('TCP FIN of the server', false, { flags: 'FIN ACK', sequence: S + 1 + page.length, acknowledgement: (C + 1 + get.length) % 2 ** 32 });
segment('TCP FIN of the client', true, { flags: 'FIN ACK', sequence: (C + 1 + get.length) % 2 ** 32, acknowledgement: S + 2 + page.length });
segment('TCP last ACK', false, { flags: 'ACK', sequence: S + 2 + page.length, acknowledgement: (C + 2 + get.length) % 2 ** 32 });
segment('TCP reset', false, { flags: 'RST ACK', sequence: 0, acknowledgement: C + 1, window: 0 });
segment('TCP SYN with other options around the segment size', true, { flags: 'SYN', sequence: C, mss: 1460, options: [1, 1, 4, 2, 2, 4, ...two(1460), 3, 3, 7, 0] });
segment('TCP with 536 bytes of data', false, { flags: 'ACK', sequence: S + 1, acknowledgement: 1, data: 'x'.repeat(536) });

// ---- the IP header
ok('IP with options', PEER, ME, 1, echo(8, 7, 4, bytes('options')), { icmp: { type: 8, code: 0, id: 7, sequence: 4, data: hex(bytes('options')) } }, { options: [148, 4, 0, 0, 1, 1, 1, 0] });
ok('bytes behind the total length', PEER, ME, 1, echo(8, 7, 5, bytes('behind')), { icmp: { type: 8, code: 0, id: 7, sequence: 5, data: hex(bytes('behind')) } }, { behind: [1, 2, 3, 4, 5] });
ok('must not be cut', PEER, ME, 1, echo(8, 7, 6, bytes('whole')), { icmp: { type: 8, code: 0, id: 7, sequence: 6, data: hex(bytes('whole')) } }, { fragment: 0x4000 });
ok('protocol nobody knows', PEER, ME, 99, bytes('what?'), {});

// ---- what is dropped without an answer
const small = echo(8, 7, 7, bytes('small'));
const fine = ip(PEER, ME, 1, small);
drop('nothing', 'length', []);
drop('one byte', 'length', [0x45]);
drop('19 bytes', 'length', fine.slice(0, 19));
drop('version 6', 'version', ip(PEER, ME, 1, small, { version: 6 }));
drop('version 0', 'version', ip(PEER, ME, 1, small, { version: 0 }));
drop('header of 16 bytes', 'length', ip(PEER, ME, 1, small, { words: 4 }));
drop('header of 0 bytes', 'length', ip(PEER, ME, 1, small, { words: 0 }));
drop('header longer than the datagram', 'length', ip(PEER, ME, 1, small, { words: 15 }));
drop('total length less than the header', 'length', ip(PEER, ME, 1, small, { total: 19 }));
drop('total length 0', 'length', ip(PEER, ME, 1, small, { total: 0 }));
drop('total length more than came', 'length', ip(PEER, ME, 1, small, { total: 21 + small.length }));
drop('total length 65535', 'length', ip(PEER, ME, 1, small, { total: 65535 }));
drop('cut short on the way', 'length', fine.slice(0, 27));
drop('wrong sum of the IP header', 'sum', ip(PEER, ME, 1, small, { sum: 0x1234 }));
drop('IP header with one wrong bit', 'sum', fine.map((b, i) => i === 15 ? b ^ 64 : b));
drop('first fragment', 'fragment', ip(PEER, ME, 1, small, { fragment: 0x2000 }));
drop('last fragment', 'fragment', ip(PEER, ME, 1, small, { fragment: 0x0001 }));
drop('fragment far behind', 'fragment', ip(PEER, ME, 1, small, { fragment: 0x1fff }));
const flip = (list, at) => list.map((b, i) => i === at ? b ^ 1 : b);
drop('wrong sum of ICMP', 'sum', flip(fine, 30));
drop('ICMP of 7 bytes', 'length', ip(PEER, ME, 1, small.slice(0, 7)));
drop('ICMP without anything', 'length', ip(PEER, ME, 1, []));
drop('wrong sum of UDP', 'sum', flip(ip(PEER, ME, 17, udp(PEER, ME, 50002, 4000, bytes('data'))), 30));
drop('UDP of 7 bytes', 'length', ip(PEER, ME, 17, udp(PEER, ME, 50002, 4000, []).slice(0, 7)));
drop('UDP length 7', 'length', ip(PEER, ME, 17, udp(PEER, ME, 50002, 4000, bytes('data'), { length: 7 })));
drop('UDP length more than came', 'length', ip(PEER, ME, 17, udp(PEER, ME, 50002, 4000, bytes('data'), { length: 13 })));
drop('UDP length 65535', 'length', ip(PEER, ME, 17, udp(PEER, ME, 50002, 4000, bytes('data'), { length: 65535, noSum: true })));
const syn = { flags: 'SYN', fromPort: 50003, toPort: 80, sequence: 5 };
drop('wrong sum of TCP', 'sum', flip(ip(PEER, ME, 6, tcp(PEER, ME, syn)), 24));
drop('TCP of 19 bytes', 'length', ip(PEER, ME, 6, tcp(PEER, ME, syn).slice(0, 19)));
drop('TCP header of 16 bytes', 'length', ip(PEER, ME, 6, tcp(PEER, ME, { ...syn, words: 4 })));
drop('TCP header longer than the segment', 'length', ip(PEER, ME, 6, tcp(PEER, ME, { ...syn, words: 6 })));

// ---- whole, but too long: answered with ICMP 3/4 that tells 576
const tooLong = [];
for (const size of [577, 626]) {
    tooLong.push({ name: `${size} bytes`, from: PEER, to: ME, hex: hex(ip(PEER, ME, 1, echo(8, 7, 8, Array.from({ length: size - 28 }, (_, i) => i % 256)))) });
}

// ---- the check sum alone, the first two from RFC 1071 and from a widely printed header
const sums = [
    { hex: '0001f203f4f5f6f7', sum: 0x220d },
    { hex: '4500007300004000401100 00c0a80001c0a800c7'.replace(' ', ''), sum: 0xb861 },
    { hex: '', sum: 65535 }, { hex: 'ff', sum: 255 }, { hex: 'ffff', sum: 0 }, { hex: '0000', sum: 65535 }, { hex: 'ffffffffff', sum: 255 },
];
for (const s of sums) if (sum([...Buffer.from(s.hex, 'hex')]) !== s.sum) throw new Error(`sum of ${s.hex}: ${sum([...Buffer.from(s.hex, 'hex')])}`);

// ---- the packing `bytes` of 09-packed-text.md, as the data of a frame carry it
function pack(list) {
    const codes = [];
    for (let i = 0; i < list.length; i += 7) {
        const group = list.slice(i, i + 7);
        let bits = 0n;
        for (let k = 0; k < 7; k++) bits = bits << 8n | BigInt(group[k] ?? 0);
        for (let k = 0; k < Math.ceil(group.length * 8 / 14); k++) codes.push(1 + Number(bits >> BigInt(42 - 14 * k) & 16383n));
        if (group.length < 7) codes.push(16384 + group.length);
    }
    if (list.length % 7 === 0) codes.push(0);
    return codes.map((c) => c > 9841 ? c - 19683 : c);
}
const packed = [fine, fine.slice(0, 28), [1], [255, 255, 255, 255, 255, 255, 255], ip(PEER, ME, 1, echo(8, 7, 3, full))].map((list) => ({ hex: hex(list), trytes: pack(list) }));

// ---- where a datagram goes, as seen from station 2
const ways = [
    ['10.18.0.1', 'station 1'], ['10.18.0.13', 'station 13'], ['10.18.0.254', 'station 14'], ['10.18.0.255', 'everybody'], ['255.255.255.255', 'everybody'],
    ['10.18.0.2', 'itself'], ['127.0.0.1', 'itself'], ['127.255.255.254', 'itself'], ['10.18.0.0', 'nowhere'], ['10.18.0.14', 'nowhere'], ['10.18.0.253', 'nowhere'],
    ['10.18.1.1', 'station 14'], ['10.17.0.1', 'station 14'], ['93.184.216.34', 'station 14'], ['0.0.0.0', 'nowhere'], ['224.0.0.1', 'nowhere'], ['240.0.0.1', 'nowhere'],
].map(([to, way]) => ({ to, way }));

// ---- answers of a name server. One without an address must be refused by a reader, and none may stop it.
const long = 'a'.repeat(63);
const answers = [
    { name: 'one address', hex: hex(tell), address: FAR },
    { name: 'an alias first', hex: hex(dns(4660, 0x8180, [1, 2, 0, 0], [...question('example.org'), ...record([192, 12], 5, 60, label('www.example.net')), ...record(label('www.example.net'), 1, 60, [192, 0, 2, 1])])), address: '192.0.2.1' },
    { name: 'capital letters', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [...question('EXAMPLE.org'), ...record([192, 12], 1, 300, address(FAR))])), address: FAR },
    { name: 'refused', hex: hex(refuse), code: 5 },
    { name: 'no such name', hex: hex(dns(4660, 0x8183, [1, 0, 0, 0], question('example.org'))), code: 3 },
    { name: 'no address in it', hex: hex(dns(4660, 0x8180, [1, 0, 0, 0], question('example.org'))) },
    { name: 'the question comes back', hex: hex(ask) },
    { name: 'another number', hex: hex(dns(4661, 0x8180, [1, 1, 0, 0], [...question('example.org'), ...record([192, 12], 1, 300, address(FAR))])) },
    { name: 'another question', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [...question('example.net'), ...record([192, 12], 1, 300, address(FAR))])) },
    { name: 'a name that points to itself', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [...question('example.org'), ...record([192, 29], 1, 300, address(FAR))])) , address: FAR },
    { name: 'a question that points to itself', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [192, 12, 0, 1, 0, 1, ...record([192, 12], 1, 300, address(FAR))])) },
    { name: 'a pointer behind the end', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [255, 255, 0, 1, 0, 1, ...record([192, 12], 1, 300, address(FAR))])) },
    { name: 'a label behind the end', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [63, 97, 98])) },
    { name: 'a name that never ends', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], label(Array(7).fill(long).join('.')))) },
    { name: '65535 answers, none there', hex: hex(dns(4660, 0x8180, [1, 65535, 65535, 65535], question('example.org'))) },
    { name: 'data longer than the message', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [...question('example.org'), 192, 12, 0, 1, 0, 1, 0, 0, 1, 44, 255, 255, 1, 2, 3, 4])) },
    { name: 'an address of 3 bytes', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [...question('example.org'), ...record([192, 12], 1, 300, [1, 2, 3])])) },
    { name: 'an address of 16 bytes and no other', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [...question('example.org'), ...record([192, 12], 28, 300, Array(16).fill(1))])) },
    { name: 'only a head', hex: hex(dns(4660, 0x8180, [1, 1, 0, 0], [])) },
    { name: 'half a head', hex: '12348180' },
    { name: 'nothing', hex: '' },
];

const note = 'Test cases of docs/spec/13-internet.md, written by tools/inet-cases.mjs from the RFCs. good: whole datagrams with what they mean; payload is '
    + 'everything behind the IP header, up to the total length. dropped: these get no answer; why is one of length, version, sum, fragment. tooLong: whole, '
    + 'answered with ICMP 3/4 and the size 576. sums: the 16-bit sum as it is sent. packed: the data of a frame. ways: where station 2 sends a datagram. '
    + 'dnsAnswers: what a reader finds that has asked with number 4660 for example.org; without address and code it takes none of it. '
    + 'The TCP datagrams from SYN to last ACK are one conversation.';
const rows = (list) => list.map((item) => '  ' + JSON.stringify(item)).join(',\n');
const parts = { good, dropped, tooLong, sums, packed, ways, dnsAnswers: answers };
process.stdout.write(`{\n "note": ${JSON.stringify(note)},\n` + Object.entries(parts).map(([key, list]) => ` "${key}": [\n${rows(list)}\n ]`).join(',\n') + '\n}\n');
