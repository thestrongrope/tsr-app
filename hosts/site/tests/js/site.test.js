// The functions of hosts/site/wwwroot/site.js that decide something without the page: run with
//   node --test hosts/site/tests/js/
// Node's own test runner: no package, no build step. site.js hands them over when it is loaded outside a browser.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const site = require('../../wwwroot/site.js');

test('TC-SITE-R33-02 a publication matches when its text contains what was typed, in any case', () => {
  assert.equal(site.matchesSearch('Holy Quran and Ameerul Momineen', 'quran'), true);
  assert.equal(site.matchesSearch('holy quran', 'QURAN'), true);
  assert.equal(site.matchesSearch('Holy Quran', 'hadith'), false);
  assert.equal(site.matchesSearch('قرآن اور امیر المومنین', 'امیر'), true);
});

test('TC-SITE-R33-03 spaces around what was typed are not searched for, and an empty box matches everything', () => {
  assert.equal(site.matchesSearch('Holy Quran', '  quran  '), true);
  assert.equal(site.matchesSearch('Holy Quran', ''), true);
  assert.equal(site.matchesSearch('Holy Quran', '   '), true);
  assert.equal(site.matchesSearch('Holy Quran', 'holy  quran'), false);
});

// The words are the page's (domains/content/site/Publication.cs writes them into the page); the script only picks one and fills in the number.
var countWords = { none: 'No matches', one: '1 publication available', many: '{count} publications available' };

test('TC-SITE-R33-04 the line above a tab counts the publications shown, in the words the page holds', () => {
  assert.equal(site.countLabel(0, countWords), 'No matches');
  assert.equal(site.countLabel(1, countWords), '1 publication available');
  assert.equal(site.countLabel(12, countWords), '12 publications available');
  assert.equal(site.countLabel(3, { none: 'n', one: 'o', many: 'Alle {count}' }), 'Alle 3');
});

// The article list's filters (issue 67, SITE-R40 to R44). The rules of which cards and which words are the build's
// (hosts/site/tests/ArticleFilterTests.cs); these are the script's own: reading the address and comparing.

test('TC-SITE-R41-04 slugify is the present site\'s function: lower case, runs of other characters become one dash, no dash at the ends', () => {
  assert.equal(site.slugify('Sample Tag'), 'sample-tag');
  assert.equal(site.slugify('  Ahl-e  Bait!! '), 'ahl-e-bait');
  assert.equal(site.slugify('--a--b--'), 'a-b');
  assert.equal(site.slugify('UPPER_case 42'), 'upper-case-42');
  assert.equal(site.slugify('قرآن'), '');
  assert.equal(site.slugify(''), '');
  assert.equal(site.slugify('İstanbul'), 'i-stanbul');
});

test('TC-SITE-R40-07 the filter is read from the address: the first value of category and tag, decoded, empty when absent', () => {
  assert.deepEqual(site.readFilter(''), { category: '', tag: '' });
  assert.deepEqual(site.readFilter('?category=core-terms'), { category: 'core-terms', tag: '' });
  assert.deepEqual(site.readFilter('?tag=Sample%20Tag&category=a'), { category: 'a', tag: 'Sample Tag' });
  assert.deepEqual(site.readFilter('?tag=a+b'), { category: '', tag: 'a b' });
  assert.deepEqual(site.readFilter('?category=a&category=b'), { category: 'a', tag: '' });
  assert.deepEqual(site.readFilter('?q=search&category='), { category: '', tag: '' });
});

test('TC-SITE-R40-08 a card matches a category only when its list holds that slug whole', () => {
  var none = { category: '', tag: '' };
  assert.equal(site.matchesFilter('|core-terms|foundations|', '', { category: 'core-terms', tag: '' }), true);
  assert.equal(site.matchesFilter('|core-terms|foundations|', '', { category: 'core', tag: '' }), false);
  assert.equal(site.matchesFilter('|core-terms|foundations|', '', { category: 'Core-Terms', tag: '' }), false);
  assert.equal(site.matchesFilter('', '', { category: 'core-terms', tag: '' }), false);
  assert.equal(site.matchesFilter('|core-terms|foundations|', '', { category: 'core-terms|foundations', tag: '' }), false);
  assert.equal(site.matchesFilter('', '', none), true);
});

test('TC-SITE-R41-05 a card matches a tag by the slugified form: the exact name, another case and a slug all find it', () => {
  var tags = '|sample-tag|other|';
  assert.equal(site.matchesFilter('', tags, { category: '', tag: 'Sample Tag' }), true);
  assert.equal(site.matchesFilter('', tags, { category: '', tag: 'sample tag' }), true);
  assert.equal(site.matchesFilter('', tags, { category: '', tag: 'sample-tag' }), true);
  assert.equal(site.matchesFilter('', tags, { category: '', tag: 'SAMPLE  TAG' }), true);
  assert.equal(site.matchesFilter('', tags, { category: '', tag: 'sample' }), false);
  assert.equal(site.matchesFilter('', '', { category: '', tag: 'Sample Tag' }), false);
});

test('TC-SITE-R41-06 a tag with no Latin letter slugifies to nothing and matches only the cards that hold such a tag, as on the present site', () => {
  assert.equal(site.matchesFilter('', '|a||', { category: '', tag: 'قرآن' }), true);
  assert.equal(site.matchesFilter('', '|a|', { category: '', tag: 'قرآن' }), false);
});

test('TC-SITE-R41-07 a category and a tag together must both match', () => {
  var filter = { category: 'a', tag: 'x' };
  assert.equal(site.matchesFilter('|a|', '|x|', filter), true);
  assert.equal(site.matchesFilter('|a|', '|y|', filter), false);
  assert.equal(site.matchesFilter('|b|', '|x|', filter), false);
});

// The words of the article list, as the page writes them into data-article-filters (domains/content/site/ArticleFilters.cs).
var texts = {
  allArticles: 'All Articles',
  defaultDescription: 'Explore our collection of articles on the path of the Ahle Bait (a.s.)',
  tagTitle: 'Articles tagged \u201C{name}\u201D',
  tagDescription: 'Showing all articles with the tag "{name}"',
  tagChip: 'Tag: {name}',
  noneTitle: 'No articles found',
  noneInCategory: ' in this category',
  noneWithTag: ' with tag "{name}"',
  hintTag: 'Try selecting a different tag',
  hintCategory: 'Try selecting a different category',
  noneForQuery: ' for "{query}"',
  hintQuery: 'Try adjusting your search terms',
};

var data = {
  texts: texts,
  categories: {
    'core-terms': { title: 'Core Terms', parent: 'Foundations', description: 'About core terms.', chip: 'Core Terms' },
    foundations: { title: 'Foundations' },
  },
  tags: { 'sample-tag': 'Sample Tag' },
};

test('TC-SITE-R40-09 the heading of a category has its parent\'s title before it and its own description under it', () => {
  assert.deepEqual(site.headingFor({ category: 'core-terms', tag: '' }, data), {
    parent: 'Foundations',
    title: 'Core Terms',
    description: 'About core terms.',
  });
  assert.deepEqual(site.headingFor({ category: 'foundations', tag: '' }, data), {
    parent: '',
    title: 'Foundations',
    description: 'Explore our collection of articles on the path of the Ahle Bait (a.s.)',
  });
});

test('TC-SITE-R41-08 the heading of a tag names it as the articles spell it, or as typed when no article has it', () => {
  assert.deepEqual(site.headingFor({ category: '', tag: 'SAMPLE tag' }, data), {
    parent: '',
    title: 'Articles tagged “Sample Tag”',
    description: 'Showing all articles with the tag "Sample Tag"',
  });
  assert.equal(site.headingFor({ category: '', tag: 'unknown tag' }, data).title, 'Articles tagged “unknown tag”');
  // A tag wins over a category, as on the present site.
  assert.equal(site.headingFor({ category: 'core-terms', tag: 'sample tag' }, data).parent, '');
});

test('TC-SITE-R43-03 an unknown category is headed by its slug and gets the default description; no filter is All Articles', () => {
  assert.deepEqual(site.headingFor({ category: 'nope', tag: '' }, data), {
    parent: '',
    title: 'nope',
    description: 'Explore our collection of articles on the path of the Ahle Bait (a.s.)',
  });
  assert.equal(site.headingFor({ category: '', tag: '' }, data).title, 'All Articles');
  // A name that exists on every object is still not a category.
  assert.equal(site.headingFor({ category: 'constructor', tag: '' }, data).title, 'constructor');
  assert.equal(site.headingFor({ category: '', tag: 'toString' }, data).title, 'Articles tagged “toString”');
});

test('TC-SITE-R43-04 the nothing-found words are the page\'s, put together for a category, a tag, or both', () => {
  assert.deepEqual(site.noMatchText({ category: 'a', tag: '' }, texts), {
    title: 'No articles found in this category',
    hint: 'Try selecting a different category',
  });
  assert.deepEqual(site.noMatchText({ category: '', tag: 'x y' }, texts), {
    title: 'No articles found with tag "x y"',
    hint: 'Try selecting a different tag',
  });
  assert.deepEqual(site.noMatchText({ category: 'a', tag: 'x' }, texts), {
    title: 'No articles found in this category with tag "x"',
    hint: 'Try selecting a different tag',
  });
});

test('TC-SITE-R42-05 a panel link is current for its own slug, an ancestor for a parent of the current one, else neither', () => {
  assert.equal(site.linkState('core-terms', 'core-terms', ''), 'current');
  assert.equal(site.linkState('core-terms', 'foundations', '|core-terms|empty|'), 'ancestor');
  assert.equal(site.linkState('other', 'foundations', '|core-terms|'), 'none');
  assert.equal(site.linkState('', 'foundations', '|core-terms|'), 'none');
  assert.equal(site.linkState('core-terms', 'solo', ''), 'none');
});

test('TC-SITE-R42-06 the chip names a category the panel lists, else shows the slug', () => {
  assert.equal(site.chipTitle('core-terms', data), 'Core Terms');
  assert.equal(site.chipTitle('foundations', data), 'foundations');
  assert.equal(site.chipTitle('nope', data), 'nope');
  assert.equal(site.chipTitle('constructor', data), 'constructor');
});

test('TC-SITE-R43-05 every word comes from the page: other words in the data give other headings', () => {
  var other = JSON.parse(JSON.stringify(data));
  other.texts.defaultDescription = 'Standard';
  other.texts.tagTitle = 'T {name}';
  other.texts.tagChip = 'C {name}';
  assert.equal(site.headingFor({ category: 'foundations', tag: '' }, other).description, 'Standard');
  assert.equal(site.headingFor({ category: '', tag: 'sample tag' }, other).title, 'T Sample Tag');
  assert.equal(site.fill('C {name}', '$& x'), 'C $& x');
});

test('TC-SITE-R52-02 a search is its trimmed text in q, and an empty one goes to the list without q', () => {
  assert.equal(site.searchTarget('/articles/', '  ahl bait  '), '/articles/?q=ahl+bait');
  assert.equal(site.searchTarget('/articles/', 'a&b=c'), '/articles/?q=a%26b%3Dc');
  assert.equal(site.searchTarget('/articles/', ''), '/articles/');
  assert.equal(site.searchTarget('/articles/', '   \t '), '/articles/');
});

test('TC-SITE-R50-03 a part of the page that throws is reported by name and the parts after it still run', () => {
  var ran = [];
  var reports = [];
  var report = function (name, error) {
    reports.push(name + ': ' + error.message);
  };
  site.attempt('first', function () { ran.push('first'); }, report);
  site.attempt('second', function () { throw new Error('boom'); }, report);
  site.attempt('third', function () { ran.push('third'); }, report);
  assert.deepEqual(ran, ['first', 'third']);
  assert.deepEqual(reports, ['second: boom']);
});

// The Lectures page (issue 88, LEC-R4 and LEC-R5): which cards show for a language and a count. The words and the cards are the page's.

test('TC-LEC-R4-02 load more shows the next 24 and stops at the total', () => {
  var groups = new Array(60).fill('en');
  var first = site.lecturesToShow(groups, '', 24);
  var second = site.lecturesToShow(groups, '', 48);
  var third = site.lecturesToShow(groups, '', 72);
  assert.deepEqual(first.show, Array.from({ length: 24 }, (_, i) => i));
  assert.deepEqual(second.show, Array.from({ length: 48 }, (_, i) => i));
  assert.deepEqual(third.show, Array.from({ length: 60 }, (_, i) => i));
  assert.equal(first.total, 60);
  assert.equal(second.total, 60);
  assert.equal(third.total, 60);
});

test('TC-LEC-R5-01 a language shows only its lectures', () => {
  var groups = ['ur-hi', 'en', '', 'ur-hi', 'ar'];
  assert.deepEqual(site.lecturesToShow(groups, 'ur-hi', 24), { show: [0, 3], total: 2 });
  assert.deepEqual(site.lecturesToShow(groups, 'en', 24), { show: [1], total: 1 });
  assert.deepEqual(site.lecturesToShow(groups, '', 24), { show: [0, 1, 2, 3, 4], total: 5 });
  assert.deepEqual(site.lecturesToShow(groups, 'ar', 24), { show: [4], total: 1 });
  assert.deepEqual(site.lecturesToShow(groups, 'ur-hi', 1), { show: [0], total: 2 });
});

// Search on the article list and the Lectures page (SITE-R60 to R67, LEC-R11 to R15). The words and the cards are the pages';
// these are the script's own pure parts: what the address and the answer hold, what is sent, what is written as text.

test('TC-SITE-R60-01 the article search sends the trimmed text, the page size of the present site and the category when there is one', () => {
  assert.equal(site.articleSearchUrl('  ahl bait ', ''), '/api/v1/search?q=ahl+bait&limit=50');
  assert.equal(site.articleSearchUrl('a&b=c', 'core-terms'), '/api/v1/search?q=a%26b%3Dc&limit=50&category=core-terms');
});

test('TC-SITE-R60-02 the search text is read from the address trimmed, empty when absent or blank', () => {
  assert.equal(site.readQuery(''), '');
  assert.equal(site.readQuery('?q=%20ahl%20bait%20'), 'ahl bait');
  assert.equal(site.readQuery('?category=a&q=x+y'), 'x y');
  assert.equal(site.readQuery('?q=%20%20'), '');
  assert.equal(site.readQuery('?q=a&q=b'), 'a');
});

test('TC-SITE-R61-01 a highlight is written as text pieces: the marks are the only markup, everything else is text', () => {
  assert.deepEqual(site.markedSegments('The <em>Zorvath</em> Timetable'), [
    { text: 'The ', mark: false },
    { text: 'Zorvath', mark: true },
    { text: ' Timetable', mark: false },
  ]);
  assert.deepEqual(site.markedSegments('no marks'), [{ text: 'no marks', mark: false }]);
  assert.deepEqual(site.markedSegments(''), []);
  // Anything else that looks like markup stays text (the API encodes the article's own markup: &lt;script&gt;).
  assert.deepEqual(site.markedSegments('<img src=x onerror=alert(1)> <em>a</em>'), [
    { text: '<img src=x onerror=alert(1)> ', mark: false },
    { text: 'a', mark: true },
  ]);
  assert.deepEqual(site.markedSegments('&lt;script&gt;<em>x</em>&lt;/script&gt;'), [
    { text: '<script>', mark: false },
    { text: 'x', mark: true },
    { text: '</script>', mark: false },
  ]);
});

test('TC-SITE-R61-02 entities the search answer holds are decoded once, as text: named, decimal and hex', () => {
  assert.equal(site.decodeEntities('Tom &amp; Jerry &quot;x&quot; &#39;y&#39; &#x27;z&#x27; &#x2F;'), 'Tom & Jerry "x" \'y\' \'z\' /');
  assert.equal(site.decodeEntities('&#1602;&#x631;&#1570;&#1606;'), 'قرآن');
  assert.equal(site.decodeEntities('&amp;lt;'), '&lt;');
  assert.equal(site.decodeEntities('&unknown; &#xZZ; &#99999999999;'), '&unknown; &#xZZ; &#99999999999;');
  assert.equal(site.decodeEntities('plain'), 'plain');
});

test('TC-SITE-R62-01 a search answer is used only when it says success and holds a list of results', () => {
  assert.deepEqual(site.searchData({ success: true, data: { results: [], searchEngine: 'elasticsearch' } }), { results: [], searchEngine: 'elasticsearch' });
  assert.throws(() => site.searchData({ success: false, error: { code: 'X', message: 'm' } }), /unexpected answer/);
  assert.throws(() => site.searchData({ success: true, data: {} }), /unexpected answer/);
  assert.throws(() => site.searchData({ success: true, data: { results: 'x' } }), /unexpected answer/);
  assert.throws(() => site.searchData(null), /unexpected answer/);
  assert.throws(() => site.searchData([]), /unexpected answer/);
});

test('TC-SITE-R62-02 the results a card can be made of: a safe slug, and the tag filter of the address', () => {
  var results = [
    { slug: 'good-one', tags: ['Sample Tag'] },
    { slug: '../evil', tags: ['Sample Tag'] },
    { slug: 'javascript:alert(1)', tags: [] },
    { slug: 'with space', tags: [] },
    { slug: '', tags: [] },
    { slug: 'untagged' },
    { slug: 'قرآن-slug', tags: ['x'] },
    { slug: 'a%20b', tags: [] },
  ];
  assert.deepEqual(site.articleResults(results, '').map((r) => r.slug), ['good-one', 'untagged', 'قرآن-slug', 'a%20b']);
  assert.deepEqual(site.articleResults(results, 'sample TAG').map((r) => r.slug), ['good-one']);
  assert.deepEqual(site.articleResults(results, 'nope').map((r) => r.slug), []);
  assert.equal(site.articleHref('good-one'), '/articles/good-one/');
  assert.equal(site.articleHref('a/b'), '');
});

test('TC-SITE-R62-03 the relevance is the score times ten, to one decimal', () => {
  assert.equal(site.relevance(1.234), '12.3');
  assert.equal(site.relevance(0), '0.0');
});

test('TC-SITE-R63-01 the nothing-found words of a search name the text, then the category and the tag, with the hint for a search', () => {
  assert.deepEqual(site.noMatchText({ category: '', tag: '', query: 'zorvath' }, texts), {
    title: 'No articles found for "zorvath"',
    hint: 'Try adjusting your search terms',
  });
  assert.deepEqual(site.noMatchText({ category: 'a', tag: 'x', query: 'q' }, texts), {
    title: 'No articles found in this category with tag "x" for "q"',
    hint: 'Try adjusting your search terms',
  });
  assert.equal(site.noMatchText({ category: '', tag: 'x' }, texts).title, 'No articles found with tag "x"');
});

test('TC-LEC-R11-01 the lecture search sends the page size, the offset, the trimmed text only when there is some, and Urdu / Hindi as hi', () => {
  assert.equal(site.lectureSearchUrl('patience', '', 0), '/api/v1/lectures/search?limit=24&offset=0&q=patience');
  assert.equal(site.lectureSearchUrl('  a b ', 'en', 24), '/api/v1/lectures/search?limit=24&offset=24&q=a+b&language=en');
  assert.equal(site.lectureSearchUrl('x', 'ur-hi', 0), '/api/v1/lectures/search?limit=24&offset=0&q=x&language=hi');
  assert.equal(site.lectureSearchUrl('x', 'ar', 0), '/api/v1/lectures/search?limit=24&offset=0&q=x&language=ar');
});

test('TC-LEC-R12-01 the count line of a search: the top results while more exist, else how many', () => {
  var words = { top: 'Showing top {count}', one: '1 result', many: '{count} results' };
  assert.equal(site.searchCountText(24, true, words), 'Showing top 24');
  assert.equal(site.searchCountText(1, false, words), '1 result');
  assert.equal(site.searchCountText(7, false, words), '7 results');
  assert.equal(site.searchCountText(1, true, words), 'Showing top 1');
});

test('TC-LEC-R12-02 a lecture card links are built from the slug and the second, never from the answer', () => {
  assert.equal(site.videoUrl('SYNTHLEC001'), 'https://www.youtube.com/watch?v=SYNTHLEC001');
  assert.equal(site.chapterUrl('SYNTHLEC001', 210), 'https://www.youtube.com/watch?v=SYNTHLEC001&t=210s');
  assert.equal(site.thumbnailUrl('SYNTHLEC001'), 'https://i.ytimg.com/vi/SYNTHLEC001/mqdefault.jpg');
  assert.equal(site.videoUrl('x"><script>'), '');
  assert.equal(site.videoUrl('short'), '');
  assert.equal(site.chapterUrl('SYNTHLEC001', '1;x'), '');
  assert.equal(site.chapterUrl('SYNTHLEC001', -1), '');
  assert.equal(site.thumbnailUrl('bad slug!!'), '');
  assert.equal(site.timestamp(78), '1:18');
  assert.equal(site.timestamp(4081), '1:08:01');
});

// fetchJson: the one place a search request is made. Each failure is a rejection with a reason; none is swallowed.
function answerWith(status, body) {
  return () => Promise.resolve({
    ok: status >= 200 && status < 300,
    status: status,
    json: () => (body === undefined ? Promise.reject(new SyntaxError('Unexpected token <')) : Promise.resolve(body)),
  });
}

test('TC-SITE-R64-01 a good answer is its JSON', async () => {
  globalThis.fetch = answerWith(200, { success: true });
  assert.deepEqual(await site.fetchJson('/x', 1000, new AbortController()), { success: true });
});

test('TC-SITE-R64-02 a status outside 2xx rejects, naming the status', async () => {
  globalThis.fetch = answerWith(429, { success: false });
  await assert.rejects(site.fetchJson('/x', 1000, new AbortController()), /status 429/);
  globalThis.fetch = answerWith(404, undefined);
  await assert.rejects(site.fetchJson('/x', 1000, new AbortController()), /status 404/);
});

test('TC-SITE-R64-03 an answer that is not JSON rejects, as the host that forwards nothing gives', async () => {
  globalThis.fetch = answerWith(200, undefined);
  await assert.rejects(site.fetchJson('/x', 1000, new AbortController()), /not JSON/);
});

test('TC-SITE-R64-04 a network failure rejects with its own error', async () => {
  globalThis.fetch = () => Promise.reject(new TypeError('fetch failed'));
  await assert.rejects(site.fetchJson('/x', 1000, new AbortController()), /fetch failed/);
});

test('TC-SITE-R64-05 a request that takes longer than the limit is cut off and rejects as a timeout', async () => {
  globalThis.fetch = (url, options) => new Promise((resolve, reject) => {
    options.signal.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')));
  });
  await assert.rejects(site.fetchJson('/x', 20, new AbortController()), /timeout/);
});

test('TC-SITE-R64-06 a request the page itself cancels rejects as an abort, which the page does not show as a failure', async () => {
  globalThis.fetch = (url, options) => new Promise((resolve, reject) => {
    options.signal.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')));
  });
  var controller = new AbortController();
  var pending = site.fetchJson('/x', 5000, controller);
  controller.abort();
  await assert.rejects(pending, (error) => error.name === 'AbortError');
});

test('TC-SITE-R65-01 a click on a result is reported with the beacon, and a beacon that cannot be sent is logged, not swallowed', () => {
  var sent = [];
  var logged = [];
  var click = { surface: 'articles', query: ' zorvath ', slug: 'a', rank: 2 };
  site.reportClick(click, { sendBeacon: (url, body) => { sent.push([url, JSON.parse(body)]); return true; } }, (message, error) => logged.push(message));
  assert.deepEqual(sent, [['/api/v1/events', { type: 'search_click', surface: 'articles', query: 'zorvath', slug: 'a', rank: 2 }]]);
  site.reportClick({ surface: 'lectures', query: '   ', slug: 'a', rank: 0 }, { sendBeacon: () => { throw new Error('no'); } }, () => logged.push('x'));
  assert.deepEqual(logged, [], 'a blank query is not reported at all');
  site.reportClick(click, { sendBeacon: () => { throw new Error('no'); } }, (message) => logged.push(message));
  assert.equal(logged.length, 1);
  site.reportClick(click, { sendBeacon: () => false }, (message) => logged.push(message));
  assert.equal(logged.length, 2);
});

// The home page's videos: the answer of GET /api/v1/youtube is checked, written as text, and replaces the cards of the build only when it differs.
function videoAnswer(videos) {
  return { success: true, data: { videos: videos }, meta: {} };
}

var firstVideo = { videoId: 'AAAAAAAAAAA', title: 'First <b>video</b>', description: 'About it.', publishedDateFormatted: 'Oct 5, 2026', views: 1234567 };

test('TC-SITE-R70-01 a valid answer gives one view per video: text only, the address built from the checked id', () => {
  var views = site.videoViews(videoAnswer([firstVideo, { videoId: 'BBBBBBBBBBB', title: 'Second', publishedDateFormatted: 'Invalid Date', views: 0 }]));
  assert.deepEqual(views, [
    { id: 'AAAAAAAAAAA', title: 'First <b>video</b>', description: 'About it.', date: 'Oct 5, 2026', views: '1,234,567 views' },
    { id: 'BBBBBBBBBBB', title: 'Second', description: '', date: '', views: '' },
  ]);
  assert.equal(site.videoUrl(views[0].id), 'https://www.youtube.com/watch?v=AAAAAAAAAAA');
  assert.equal(site.thumbnailUrl(views[0].id, 'hqdefault'), 'https://i.ytimg.com/vi/AAAAAAAAAAA/hqdefault.jpg');
});

test('TC-SITE-R70-02 a video without a checked id or a title is left out; at most six are kept', () => {
  var odd = [
    { videoId: 'short', title: 'x' },
    { videoId: 'A"><script>', title: 'x' },
    { videoId: 'CCCCCCCCCCC', title: '  ' },
    null,
    'text',
  ];
  var seven = [0, 1, 2, 3, 4, 5, 6].map((n) => ({ videoId: 'DDDDDDDDDD' + n, title: 'T' + n }));
  assert.deepEqual(site.videoViews(videoAnswer(odd.concat([firstVideo]))).map((view) => view.id), ['AAAAAAAAAAA']);
  assert.equal(site.videoViews(videoAnswer(seven)).length, 6);
});

test('TC-SITE-R70-03 an answer of another shape, or with no usable video, is rejected with a reason', () => {
  assert.throws(() => site.videoViews(null), /unexpected answer/);
  assert.throws(() => site.videoViews({ success: false, data: { videos: [firstVideo] } }), /unexpected answer/);
  assert.throws(() => site.videoViews({ success: true, data: { videos: 'x' } }), /unexpected answer/);
  assert.throws(() => site.videoViews(videoAnswer([])), /no usable video/);
  assert.throws(() => site.videoViews(videoAnswer([{ videoId: 'bad', title: 'x' }])), /no usable video/);
});

test('TC-SITE-R70-04 the cards are replaced only when the answer differs from the ones of the build', async () => {
  var built = JSON.stringify(site.videoViews(videoAnswer([firstVideo])).map(site.videoKey));
  var shown = [];
  var logged = [];
  var get = (body) => () => Promise.resolve(body);
  await site.refreshVideos(get(videoAnswer([firstVideo])), built, (views) => shown.push(views), (message) => logged.push(message));
  assert.deepEqual(shown, [], 'the same answer changes nothing');
  var newer = Object.assign({}, firstVideo, { views: 1234999 });
  await site.refreshVideos(get(videoAnswer([newer])), built, (views) => shown.push(views), (message) => logged.push(message));
  assert.equal(shown.length, 1);
  assert.equal(shown[0][0].views, '1,234,999 views');
  assert.deepEqual(logged, []);
});

test('TC-SITE-R70-05 when the answer cannot be had or is wrong the cards stay and the problem is logged, never thrown', async () => {
  var shown = [];
  var logged = [];
  var run = (get) => site.refreshVideos(get, '[]', (views) => shown.push(views), (message, error) => logged.push([message, String(error)]));
  await run(() => Promise.reject(new Error('status 502')));
  await run(() => Promise.resolve({ success: false }));
  await run(() => Promise.resolve(videoAnswer([])));
  assert.deepEqual(shown, []);
  assert.equal(logged.length, 3);
  assert.match(logged[0][1], /status 502/);
  assert.match(logged[1][1], /unexpected answer/);
  assert.match(logged[2][1], /no usable video/);
});
