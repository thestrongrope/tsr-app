// The site's one script: the theme switch, the menu, the publications page, the article list's filters, the Lectures page's language filter, load more and search, the article list's search, the home page's category cards and its search box. No framework and no other script.
// It only adds and removes classes the stylesheet already has (hosts/site/tests/StylesheetTests.cs reads the
// classList calls below, and the class lists the publications page and the article list hand over in their data- attributes), and it keeps what the present website keeps: localStorage key "theme", "light" or "dark".
// It holds no sentence a reader sees: the pages write every one (the publications page's count lines and summary labels, the article
// list's data-article-filters "texts") and the script picks one and fills in a name or a number.
(function () {
  'use strict';

  // The publications page's search: the text contains what was typed, in any case; an empty box matches everything.
  function matchesSearch(text, typed) {
    return text.toLowerCase().indexOf(typed.trim().toLowerCase()) !== -1;
  }

  // "{name}" or "{count}" in one of the page's words is where the value goes. Split and join, so a "$" in the value is only text.
  function fillIn(template, placeholder, value) {
    return template.split(placeholder).join(value);
  }

  function fill(template, name) {
    return fillIn(template, '{name}', name);
  }

  // The line above a tab's publications, for the number shown, in the words the page holds (words: none, one, many).
  function countLabel(count, words) {
    if (count === 0) {
      return words.none;
    }
    return count === 1 ? words.one : fillIn(words.many, '{count}', String(count));
  }

  // Runs one part of the page's setup. A part that throws is reported (never swallowed) and does not stop the parts after it.
  function attempt(name, setUp, report) {
    try {
      setUp();
    } catch (error) {
      report(name, error);
    }
  }

  function reportToConsole(name, error) {
    console.error('site.js: ' + name + ' failed', error);
  }

  // The home page's search: the trimmed text in q, and no q at all for an empty box, as the present website's search bar does.
  function searchTarget(action, typed) {
    var text = typed.trim();
    return text ? action + '?' + new URLSearchParams({ q: text }).toString() : action;
  }

  // The article list's filters. Which category and tag slugs a card holds, the tree, the counts and every sentence were decided
  // when the site was built (domains/content/site/ArticleFilters.cs); the functions here read the address, compare and fill in names.
  function has(object, key) {
    return Object.prototype.hasOwnProperty.call(object, key);
  }

  // The present website's slugify (ArticlesList.tsx): the form every tag is compared in.
  function slugify(text) {
    return text.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/(^-|-$)/g, '');
  }

  // ?category= and ?tag=: the first value of each, decoded; empty when absent or empty.
  function readFilter(search) {
    var params = new URLSearchParams(search);
    return { category: params.get('category') || '', tag: params.get('tag') || '' };
  }

  // A card's categories and tags are "|a|b|" lists; a filter that is set must match, both when both are set.
  function matchesFilter(categories, tags, filter) {
    if (filter.category && (filter.category.indexOf('|') !== -1 || categories.indexOf('|' + filter.category + '|') === -1)) {
      return false;
    }
    return !filter.tag || tags.indexOf('|' + slugify(filter.tag) + '|') !== -1;
  }

  // The heading and the line under it. A tag wins over a category. An unknown category is headed by its slug.
  function headingFor(filter, data) {
    var texts = data.texts;
    if (filter.tag) {
      var name = has(data.tags, slugify(filter.tag)) ? data.tags[slugify(filter.tag)] : filter.tag;
      return { parent: '', title: fill(texts.tagTitle, name), description: fill(texts.tagDescription, name) };
    }
    if (!filter.category) {
      return { parent: '', title: texts.allArticles, description: texts.defaultDescription };
    }
    var category = has(data.categories, filter.category) ? data.categories[filter.category] : {};
    return {
      parent: category.parent || '',
      title: category.title || filter.category,
      description: category.description || texts.defaultDescription,
    };
  }

  // The chip beside "Filter by Category": the title of a category the panel lists, else the slug, as the present site does.
  function chipTitle(category, data) {
    return has(data.categories, category) && data.categories[category].chip ? data.categories[category].chip : category;
  }

  // The present website's box for a filter that finds no article.
  function noMatchText(filter, texts) {
    var title = texts.noneTitle;
    title += filter.category ? texts.noneInCategory : '';
    title += filter.tag ? fill(texts.noneWithTag, filter.tag) : '';
    title += filter.query ? fillIn(texts.noneForQuery, '{query}', filter.query) : '';
    var hint = filter.query ? texts.hintQuery : filter.tag ? texts.hintTag : filter.category ? texts.hintCategory : '';
    return { title: title, hint: hint };
  }

  // A panel link is the current category, the parent of it (children is that parent's "|a|b|" list), or neither.
  function linkState(category, slug, children) {
    if (!category) {
      return 'none';
    }
    if (category === slug) {
      return 'current';
    }
    return category.indexOf('|') === -1 && children.indexOf('|' + category + '|') !== -1 ? 'ancestor' : 'none';
  }

  // The Lectures page: the cards to show for a language, the first count of them. groups is each card's data-language in page order;
  // language is '' for All or a group. total is how many cards match; show is the indexes of the first count of those.
  function lecturesToShow(groups, language, count) {
    var matching = [];
    groups.forEach(function (group, index) {
      if (language === '' || group === language) {
        matching.push(index);
      }
    });
    return { show: matching.slice(0, count), total: matching.length };
  }

  // Search (the article list and the Lectures page). The API's answer is untrusted: nothing of it is written as markup, and an
  // address or a count that is not built here from a checked part is not used. The page's sentences are filled in with fillIn.
  var SEARCH_ADDRESS = '/api/v1/search';
  var LECTURE_SEARCH_ADDRESS = '/api/v1/lectures/search';
  var EVENTS_ADDRESS = '/api/v1/events';
  var VIDEOS_ADDRESS = '/api/v1/youtube?limit=6';
  var VIDEOS_SHOWN = 6;
  var ARTICLE_LIMIT = 50;
  var LECTURE_LIMIT = 24;
  var SEARCH_TIMEOUT_MS = 10000;
  var SEARCH_DEBOUNCE_MS = 300;
  var TAGS_SHOWN = 4;
  var VIDEO_ID = /^[A-Za-z0-9_-]{11}$/;
  var SAFE_SLUG = /^[^/\\?#:\s]+$/;

  // ?q=: the first value, trimmed; empty when absent or blank.
  function readQuery(search) {
    return (new URLSearchParams(search).get('q') || '').trim();
  }

  function articleSearchUrl(query, category) {
    var params = new URLSearchParams({ q: query.trim(), limit: String(ARTICLE_LIMIT) });
    if (category) {
      params.set('category', category);
    }
    return SEARCH_ADDRESS + '?' + params.toString();
  }

  // The present website sends 'hi' for "Urdu / Hindi"; the page's group is 'ur-hi'.
  function lectureSearchUrl(query, language, offset) {
    var params = new URLSearchParams({ limit: String(LECTURE_LIMIT), offset: String(offset) });
    if (query.trim()) {
      params.set('q', query.trim());
    }
    if (language) {
      params.set('language', language === 'ur-hi' ? 'hi' : language);
    }
    return LECTURE_SEARCH_ADDRESS + '?' + params.toString();
  }

  // The five named entities the API's encoder writes and the decimal and hex forms, decoded in one pass, so "&amp;lt;" is "&lt;".
  function decodeEntities(text) {
    return text.replace(/&(?:#x([0-9a-f]+)|#([0-9]+)|(amp|lt|gt|quot|apos));/gi, function (match, hex, decimal, name) {
      if (name) {
        return { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" }[name.toLowerCase()];
      }
      var code = hex ? parseInt(hex, 16) : parseInt(decimal, 10);
      var usable = code > 0 && code <= 0x10ffff && (code < 0xd800 || code > 0xdfff);
      return usable ? String.fromCodePoint(code) : match;
    });
  }

  // A highlight or a plain text as pieces of text: the pieces between the literal marks <em> and </em> are marked, and no other markup is read.
  function markedSegments(text) {
    var segments = [];
    var mark = false;
    text.split(/(<em>|<\/em>)/).forEach(function (piece) {
      if (piece === '<em>' || piece === '</em>') {
        mark = piece === '<em>';
      } else if (piece !== '') {
        segments.push({ text: decodeEntities(piece), mark: mark });
      }
    });
    return segments;
  }

  function plainText(text) {
    return markedSegments(text).map(function (segment) {
      return segment.text;
    }).join('');
  }

  // The answer of a search route: its data when it says success and holds a list of results.
  function searchData(body) {
    if (!body || body.success !== true || !body.data || !Array.isArray(body.data.results)) {
      throw new Error('unexpected answer');
    }
    return body.data;
  }

  function fetchJson(url, timeoutMs, controller) {
    var timedOut = false;
    var timer = setTimeout(function () {
      timedOut = true;
      controller.abort();
    }, timeoutMs);
    return fetch(url, { signal: controller.signal, headers: { Accept: 'application/json' } })
      .then(function (response) {
        if (!response.ok) {
          throw new Error('status ' + response.status);
        }
        return response.json().catch(function () {
          throw new Error('answer is not JSON');
        });
      })
      .catch(function (error) {
        throw timedOut ? new Error('timeout after ' + timeoutMs + ' ms') : error;
      })
      .finally(function () {
        clearTimeout(timer);
      });
  }

  function articleHref(slug) {
    return typeof slug === 'string' && slug[0] !== '.' && SAFE_SLUG.test(slug) ? '/articles/' + slug + '/' : '';
  }

  // The results an article card can be made of: an object with a slug that is one safe path segment, and the address's tag when there is one.
  function articleResults(results, tag) {
    return results.filter(function (item) {
      if (!item || typeof item !== 'object' || articleHref(item.slug) === '') {
        return false;
      }
      return !tag || (Array.isArray(item.tags) ? item.tags : []).some(function (own) {
        return typeof own === 'string' && slugify(own) === slugify(tag);
      });
    });
  }

  function relevance(score) {
    return (score * 10).toFixed(1);
  }

  function videoUrl(slug) {
    return typeof slug === 'string' && VIDEO_ID.test(slug) ? 'https://www.youtube.com/watch?v=' + slug : '';
  }

  function chapterUrl(slug, seconds) {
    return videoUrl(slug) !== '' && Number.isInteger(seconds) && seconds >= 0 ? videoUrl(slug) + '&t=' + seconds + 's' : '';
  }

  function thumbnailUrl(slug, quality) {
    return videoUrl(slug) === '' ? '' : 'https://i.ytimg.com/vi/' + slug + '/' + (quality || 'mqdefault') + '.jpg';
  }

  function textOf(value) {
    return typeof value === 'string' ? value : '';
  }

  // The home page's videos from the answer of the videos route: the first six with a checked id and a title, as text only.
  // Throws when the answer is not the route's or holds no usable video.
  function videoViews(body) {
    if (!body || body.success !== true || !body.data || !Array.isArray(body.data.videos)) {
      throw new Error('unexpected answer');
    }
    var views = body.data.videos.filter(function (video) {
      return video && typeof video === 'object' && videoUrl(video.videoId) !== '' && textOf(video.title).trim() !== '';
    }).slice(0, VIDEOS_SHOWN).map(function (video) {
      var date = textOf(video.publishedDateFormatted);
      return {
        id: video.videoId,
        title: video.title,
        description: textOf(video.description),
        date: date === 'Invalid Date' ? '' : date,
        views: typeof video.views === 'number' && video.views > 0 ? video.views.toLocaleString('en-US') + ' views' : '',
      };
    });
    if (views.length === 0) {
      throw new Error('no usable video');
    }
    return views;
  }

  // What the page writes into data-videos for each card of the build (Home.VideoKeys): the card is replaced when these differ.
  function videoKey(view) {
    return { id: view.id, title: view.title, date: view.date, views: view.views };
  }

  // Asks for the videos and shows them when they differ from the build's (builtKeys, the page's JSON). Never rejects: a failure is logged.
  function refreshVideos(get, builtKeys, show, log) {
    return get().then(videoViews).then(function (views) {
      if (JSON.stringify(views.map(videoKey)) !== JSON.stringify(JSON.parse(builtKeys))) {
        show(views);
      }
    }).catch(function (error) {
      log('the home page videos were not refreshed', error);
    });
  }

  function pad(number) {
    return number < 10 ? '0' + number : String(number);
  }

  // "1:18" for 78 seconds, "1:08:01" for 4081: the page's Lectures.Timestamp.
  function timestamp(seconds) {
    var hours = Math.floor(seconds / 3600);
    var minutes = Math.floor((seconds % 3600) / 60);
    var rest = Math.floor(seconds % 60);
    return hours > 0 ? hours + ':' + pad(minutes) + ':' + pad(rest) : minutes + ':' + pad(rest);
  }

  // The line over a lecture search's results: the top ones while the API holds more, else how many (words: top, one, many).
  function searchCountText(count, hasMore, words) {
    if (hasMore) {
      return fillIn(words.top, '{count}', String(count));
    }
    return count === 1 ? words.one : fillIn(words.many, '{count}', String(count));
  }

  // A click on a search result goes to the events route with the beacon, as the present website does; a blank search is not reported.
  // The page must never break on it, and a click that could not be sent is logged.
  function reportClick(click, navigatorObject, log) {
    var query = click.query.trim();
    if (query === '') {
      return;
    }
    var body = JSON.stringify({ type: 'search_click', surface: click.surface, query: query, slug: click.slug, rank: click.rank });
    try {
      if (!navigatorObject.sendBeacon(EVENTS_ADDRESS, body)) {
        log('search click not sent: the browser refused the beacon');
      }
    } catch (error) {
      log('search click not sent', error);
    }
  }

  // Outside a browser (hosts/site/tests/js) the file only hands over the functions above.
  if (typeof document === 'undefined') {
    module.exports = {
      matchesSearch: matchesSearch,
      countLabel: countLabel,
      slugify: slugify,
      readFilter: readFilter,
      matchesFilter: matchesFilter,
      headingFor: headingFor,
      chipTitle: chipTitle,
      noMatchText: noMatchText,
      linkState: linkState,
      fill: fill,
      searchTarget: searchTarget,
      attempt: attempt,
      lecturesToShow: lecturesToShow,
      readQuery: readQuery,
      articleSearchUrl: articleSearchUrl,
      lectureSearchUrl: lectureSearchUrl,
      decodeEntities: decodeEntities,
      markedSegments: markedSegments,
      searchData: searchData,
      fetchJson: fetchJson,
      articleHref: articleHref,
      articleResults: articleResults,
      relevance: relevance,
      videoUrl: videoUrl,
      chapterUrl: chapterUrl,
      thumbnailUrl: thumbnailUrl,
      videoViews: videoViews,
      videoKey: videoKey,
      refreshVideos: refreshVideos,
      timestamp: timestamp,
      searchCountText: searchCountText,
      reportClick: reportClick,
    };
    return;
  }

  var root = document.documentElement;

  function saveTheme(theme) {
    try {
      localStorage.setItem('theme', theme);
    } catch (e) {
      /* no storage: the choice lasts for this page only */
    }
  }

  function setUpTheme() {
    var themeButton = document.querySelector('[data-theme-toggle]');
    if (themeButton) {
      themeButton.addEventListener('click', function () {
        var dark = root.classList.toggle('dark');
        saveTheme(dark ? 'dark' : 'light');
      });
    }
  }

  // The publications page (domains/content/site/PublicationsPage.razor) writes every language's group and hides what
  // needs this script. Here: show those, then one group at a time, filtered by the search box. Which publications there
  // are, their groups and their order were decided when the site was built.
  function setUpPublications(page) {
    var tabList = page.querySelector('[role="tablist"]');
    var tabs = page.querySelectorAll('[data-publications-tab]');
    var panels = page.querySelectorAll('[data-publications-panel]');
    var searchBox = page.querySelector('[data-publications-search]');
    var search = searchBox.querySelector('input');
    var active = tabs[0].getAttribute('data-publications-tab');
    var countWords = {
      none: page.getAttribute('data-count-none'),
      one: page.getAttribute('data-count-one'),
      many: page.getAttribute('data-count-many'),
    };

    function show() {
      tabs.forEach(function (tab) {
        var chosen = tab.getAttribute('data-publications-tab') === active;
        tab.className = tabList.getAttribute(chosen ? 'data-active-class' : 'data-inactive-class');
        tab.lastElementChild.className = tabList.getAttribute(chosen ? 'data-count-active-class' : 'data-count-inactive-class');
        tab.setAttribute('aria-selected', chosen ? 'true' : 'false');
      });
      panels.forEach(function (group) {
        group.hidden = group.getAttribute('data-publications-panel') !== active;
        var shown = 0;
        group.querySelectorAll('[data-search-text]').forEach(function (card) {
          card.hidden = !matchesSearch(card.getAttribute('data-search-text'), search.value);
          shown += card.hidden ? 0 : 1;
        });
        group.querySelector('[data-publications-count]').textContent = countLabel(shown, countWords);
      });
    }

    tabs.forEach(function (tab) {
      tab.addEventListener('click', function () {
        active = tab.getAttribute('data-publications-tab');
        show();
      });
    });
    search.addEventListener('input', show);

    // A summary is cut to two lines until "more" opens it.
    page.querySelectorAll('[data-summary-toggle]').forEach(function (button) {
      var summary = button.parentNode.querySelector('[data-summary]');
      var moreLabel = button.textContent;
      var lessLabel = button.getAttribute('data-less-label');
      summary.classList.add('line-clamp-2');
      button.hidden = false;
      button.addEventListener('click', function () {
        var cut = summary.classList.toggle('line-clamp-2');
        button.textContent = cut ? moreLabel : lessLabel;
      });
    });

    tabList.hidden = false;
    searchBox.hidden = false;
    show();
  }

  function setUpPublicationsPage() {
    var publications = document.querySelector('[data-publications]');
    if (publications) {
      setUpPublications(publications);
    }
  }

  // The article list (domains/content/site/ArticleIndexPage.razor) is written whole. With ?category= or ?tag= this hides the
  // cards that do not match, words the heading, marks the active link and closes the panel; nothing is asked of the server.
  function setUpArticleFilters(page) {
    var filter = readFilter(location.search);
    var filtered = filter.category !== '' || filter.tag !== '';
    var data = JSON.parse(page.getAttribute('data-article-filters'));
    var shown = 0;

    page.querySelectorAll('[data-categories]').forEach(function (card) {
      var match = matchesFilter(card.getAttribute('data-categories'), card.getAttribute('data-tags'), filter);
      if (match) {
        card.classList.remove('hidden');
        shown += 1;
      } else {
        card.classList.add('hidden');
      }
    });

    if (filtered) {
      var heading = headingFor(filter, data);
      var title = page.querySelector('[data-filter-heading]');
      title.textContent = '';
      if (heading.parent) {
        var parent = document.createElement('span');
        parent.className = page.getAttribute('data-parent-class');
        parent.textContent = heading.parent + ' / ';
        title.appendChild(parent);
      }
      title.appendChild(document.createTextNode(heading.title));
      page.querySelector('[data-filter-description]').textContent = heading.description;
      page.querySelector('[data-filter-reset]').hidden = false;
    }

    var none = page.querySelector('[data-filter-none]');
    if (none && filtered && shown === 0) {
      var words = noMatchText(filter, data.texts);
      page.querySelector('[data-filter-none-title]').textContent = words.title;
      page.querySelector('[data-filter-none-hint]').textContent = words.hint;
      none.hidden = false;
    }

    var toggle = page.querySelector('[data-filter-toggle]');
    if (!toggle) {
      return;
    }

    var body = page.querySelector('[data-filter-body]');
    var arrow = page.querySelector('[data-filter-arrow]');
    function setPanel(open) {
      body.hidden = !open;
      arrow.classList.toggle('rotate-180', open);
      toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    }
    toggle.addEventListener('click', function () {
      setPanel(body.hidden);
    });
    setPanel(!filtered && readQuery(location.search) === '');

    if (filter.category) {
      var categoryChip = page.querySelector('[data-filter-chip="category"]');
      categoryChip.textContent = chipTitle(filter.category, data);
      categoryChip.hidden = false;
    }
    if (filter.tag) {
      var tagChip = page.querySelector('[data-filter-chip="tag"]');
      tagChip.textContent = fill(data.texts.tagChip, filter.tag);
      tagChip.hidden = false;
    }

    page.querySelectorAll('[data-filter-link]').forEach(function (link) {
      var state = link.hasAttribute('data-filter-all')
        ? (filtered ? 'none' : 'current')
        : linkState(filter.category, link.getAttribute('data-category'), link.getAttribute('data-children'));
      link.className = link.getAttribute('data-' + state + '-class');
    });

    // Each parent's subcategories are closed until its arrow opens them.
    page.querySelectorAll('[data-subcategory-toggle]').forEach(function (button) {
      var slug = button.getAttribute('data-subcategory-toggle');
      var list = page.querySelector('[data-subcategories="' + CSS.escape(slug) + '"]');
      var icon = button.querySelector('svg');
      var state = linkState(filter.category, slug, button.getAttribute('data-children'));
      button.className = button.getAttribute(state === 'none' ? 'data-none-class' : 'data-active-class');
      function setList(open) {
        list.hidden = !open;
        icon.classList.toggle('rotate-180', open);
        button.setAttribute('aria-label', open ? 'Collapse subcategories' : 'Expand subcategories');
      }
      button.addEventListener('click', function () {
        setList(list.hidden);
      });
      button.hidden = false;
      setList(false);
    });
  }

  // The home page's category cards (domains/content/site/HomePage.razor) write every card's subcategories open and their toggle
  // button hidden. Here: show the buttons and close the lists, as the present website starts; a button opens and closes its own
  // card, and a card is independent of the others.
  function setUpHomeCategories() {
    document.querySelectorAll('[data-category-card]').forEach(function (card) {
      var button = card.querySelector('[data-category-card-toggle]');
      var list = card.querySelector('[data-category-card-list]');
      if (!button || !list) {
        return;
      }
      var arrow = button.querySelector('svg');
      function setOpen(open) {
        list.hidden = !open;
        arrow.classList.toggle('rotate-180', open);
        button.setAttribute('aria-label', open ? 'Collapse' : 'Expand');
      }
      button.addEventListener('click', function () {
        setOpen(list.hidden);
      });
      button.hidden = false;
      setOpen(false);
    });
  }

  function setUpArticleFiltersPage() {
    var articleList = document.querySelector('[data-article-list]');
    if (articleList) {
      setUpArticleFilters(articleList);
    }
  }

  // The home page's search box is a plain GET form; here it sends the trimmed text, and nothing for an empty box.
  function setUpArticleSearch() {
    document.querySelectorAll('form[data-article-search]').forEach(function (form) {
      form.addEventListener('submit', function (event) {
        event.preventDefault();
        location.assign(searchTarget(form.getAttribute('action'), form.querySelector('input[name="q"]').value));
      });
    });
  }

  function logSearchProblem(message, error) {
    console.error('site.js: ' + message, error);
  }

  function sendClick(click) {
    reportClick(click, navigator, logSearchProblem);
  }

  // Text from the API goes in as text nodes and <em> elements only (markedSegments), never as markup.
  function setMarked(element, text) {
    element.textContent = '';
    markedSegments(text).forEach(function (segment) {
      if (segment.mark) {
        var mark = document.createElement('em');
        mark.textContent = segment.text;
        element.appendChild(mark);
      } else {
        element.appendChild(document.createTextNode(segment.text));
      }
    });
  }

  // The first highlight of a field, else the field itself ('' when it is not text).
  function highlighted(item, field) {
    var list = item.highlights && item.highlights[field];
    var text = Array.isArray(list) && typeof list[0] === 'string' ? list[0] : item[field];
    return typeof text === 'string' ? text : '';
  }

  // The first element of a result's template marked data-slot="name" (compared, not built into a selector).
  function slot(card, name) {
    return Array.prototype.find.call(card.querySelectorAll('[data-slot]'), function (element) {
      return element.getAttribute('data-slot') === name;
    });
  }

  // One article result, made from the page's template: the same card as the list's.
  function articleCard(template, item, rank, context) {
    var card = template.content.firstElementChild.cloneNode(true);
    card.setAttribute('href', articleHref(item.slug));
    var badges = slot(card, 'categories');
    var slugs = Array.isArray(item.categories) ? item.categories : [];
    slugs.forEach(function (categorySlug) {
      var badge = document.createElement('span');
      badge.className = badges.getAttribute('data-badge-class');
      badge.textContent = has(context.data.categories, categorySlug) ? context.data.categories[categorySlug].title : String(categorySlug);
      badges.appendChild(badge);
    });
    if (slugs.length === 0) {
      badges.remove();
    }
    setMarked(slot(card, 'title'), highlighted(item, 'title'));
    var excerpt = highlighted(item, 'excerpt');
    if (excerpt === '') {
      slot(card, 'excerpt').remove();
    } else {
      setMarked(slot(card, 'excerpt'), excerpt);
    }
    if (typeof item.score === 'number') {
      slot(card, 'relevance').textContent = fillIn(context.data.texts.relevance, '{score}', relevance(item.score));
    } else {
      slot(card, 'relevance').remove();
    }
    card.addEventListener('click', function () {
      sendClick({ surface: 'articles', query: context.query, slug: item.slug, rank: rank });
    });
    return card;
  }

  // One video card from the page's template; the text goes in as text, the addresses are made from the checked id.
  function videoCard(template, view) {
    var card = template.content.firstElementChild.cloneNode(true);
    card.setAttribute('href', videoUrl(view.id));
    var image = slot(card, 'image');
    image.setAttribute('src', thumbnailUrl(view.id, 'hqdefault'));
    image.setAttribute('alt', view.title);
    slot(card, 'title').textContent = view.title;
    ['description', 'date', 'views'].forEach(function (name) {
      if (view[name] === '') {
        slot(card, name).remove();
      } else {
        slot(card, name).textContent = view[name];
      }
    });
    return card;
  }

  // The home page's videos (HomePage.razor) are written at build time; once loaded the script asks the API for the newest.
  function setUpHomeVideos() {
    var grid = document.querySelector('[data-video-cards]');
    var template = document.querySelector('template[data-video-card]');
    if (!grid || !template) {
      return;
    }
    refreshVideos(function () {
      return fetchJson(VIDEOS_ADDRESS, SEARCH_TIMEOUT_MS, new AbortController());
    }, grid.getAttribute('data-videos'), function (views) {
      grid.replaceChildren.apply(grid, views.map(function (view) {
        return videoCard(template, view);
      }));
    }, logSearchProblem);
  }

  // The article list's search (domains/content/site/ArticleIndexPage.razor). ?q= in the address is searched through the API; the
  // list is written whole and stays when the search cannot be made, with a visible sentence. The box is a form that goes to the
  // list with ?q=, so a search is a page load and the back button works.
  function setUpArticleListSearch(page) {
    var box = page.querySelector('[data-search-box]');
    var results = page.querySelector('[data-search-results]');
    var template = page.querySelector('template[data-article-result]');
    if (!box || !results || !template) {
      return;
    }
    var input = box.querySelector('input[name="q"]');
    var clear = box.querySelector('[data-search-clear]');
    var query = readQuery(location.search);
    var filter = readFilter(location.search);
    var data = JSON.parse(page.getAttribute('data-article-filters'));
    input.value = query;
    clear.hidden = query === '';
    input.addEventListener('input', function () {
      clear.hidden = input.value === '';
    });
    clear.addEventListener('click', function () {
      location.assign(box.querySelector('form').getAttribute('action'));
    });
    box.hidden = false;
    if (query === '') {
      return;
    }

    var list = page.querySelector('[data-article-cards]');
    var loading = page.querySelector('[data-search-loading]');
    var failure = page.querySelector('[data-search-error]');
    var found = page.querySelector('[data-search-found]');
    var none = page.querySelector('[data-filter-none]');
    var context = { data: data, query: query };

    function showResults(answer) {
      var items = articleResults(answer.results, filter.tag);
      found.textContent = fillIn(fillIn(data.texts.found, '{count}', String(items.length)), '{engine}', String(answer.searchEngine || 'elasticsearch'));
      found.hidden = false;
      if (list) {
        list.hidden = true;
      }
      if (items.length === 0 && none) {
        var words = noMatchText({ category: filter.category, tag: filter.tag, query: query }, data.texts);
        page.querySelector('[data-filter-none-title]').textContent = words.title;
        page.querySelector('[data-filter-none-hint]').textContent = words.hint;
        none.hidden = false;
        return;
      }
      if (none) {
        none.hidden = true;
      }
      items.forEach(function (item, rank) {
        results.appendChild(articleCard(template, item, rank, context));
      });
      results.hidden = false;
    }

    function showFailure(error) {
      logSearchProblem('the article search failed', error);
      results.textContent = '';
      results.hidden = true;
      found.hidden = true;
      if (list) {
        list.hidden = false;
      }
      failure.textContent = data.texts.searchFailed;
      failure.hidden = false;
    }

    page.querySelector('[data-search-loading-text]').textContent = data.texts.searching;
    loading.hidden = false;
    if (list) {
      list.hidden = true;
    }
    if (none) {
      none.hidden = true;
    }
    fetchJson(articleSearchUrl(query, filter.category), SEARCH_TIMEOUT_MS, new AbortController())
      .then(searchData)
      .then(function (answer) {
        loading.hidden = true;
        showResults(answer);
      })
      .catch(function (error) {
        loading.hidden = true;
        showFailure(error);
      });
  }

  function setUpArticleListSearchPage() {
    var articleList = document.querySelector('[data-article-list]');
    if (articleList) {
      setUpArticleListSearch(articleList);
    }
  }

  // The Lectures page's search (domains/content/site/LecturesPage.razor). It owns the results grid, the status lines and the count
  // line while a search is shown; stop() hands the page back to the browse view. Each search is numbered: an answer that is not
  // the newest, or that came after stop(), is dropped without a word, and one that cannot be had is shown and logged.
  function createLectureSearch(page, browse) {
    var texts = {};
    ['searching', 'none-title', 'none-hint', 'top', 'one', 'many', 'loading-more', 'chapters-one', 'chapters-many', 'failed'].forEach(function (name) {
      texts[name] = page.getAttribute('data-text-' + name);
    });
    var results = page.querySelector('[data-search-results]');
    var loading = page.querySelector('[data-search-loading]');
    var failure = page.querySelector('[data-search-error]');
    var none = page.querySelector('[data-search-none]');
    var cardTemplate = page.querySelector('template[data-lecture-result]');
    var momentTemplate = page.querySelector('template[data-lecture-moment]');
    var chapterTemplate = page.querySelector('template[data-lecture-chapter]');
    var moreButton = browse.more.querySelector('button');
    var moreLabel = moreButton.textContent;
    var state = { active: false, query: '', language: '', items: [], total: 0, id: 0, controller: null };
    var words = { top: texts.top, one: texts.one, many: texts.many };

    function track(link, item, rank) {
      link.addEventListener('click', function () {
        sendClick({ surface: 'lectures', query: state.query, slug: item.slug, rank: rank });
      });
    }

    function fillLink(entry, slug, chapter) {
      var link = slot(entry, 'link');
      link.setAttribute('href', chapterUrl(slug, chapter.start_sec));
      slot(entry, 'time').textContent = '\u25B6 ' + timestamp(chapter.start_sec);
      return link;
    }

    function chapterList(item, name, template, highlight) {
      var chapters = Array.isArray(item[name]) ? item[name] : [];
      return chapters.filter(function (chapter) {
        return chapter && typeof chapter.title === 'string' && chapterUrl(item.slug, chapter.start_sec) !== '';
      }).map(function (chapter) {
        var entry = template.content.firstElementChild.cloneNode(true);
        var link = fillLink(entry, item.slug, chapter);
        var source = highlight && chapter.highlight && Array.isArray(chapter.highlight.title) && typeof chapter.highlight.title[0] === 'string' ? chapter.highlight.title[0] : chapter.title;
        setMarked(slot(entry, 'title'), source);
        return { entry: entry, link: link };
      });
    }

    function lectureCard(item, rank) {
      var video = videoUrl(item.slug);
      var card = cardTemplate.content.firstElementChild.cloneNode(true);
      var thumbLink = slot(card, 'thumb-link');
      var titleLink = slot(card, 'title-link');
      var title = highlighted(item, 'title');
      thumbLink.setAttribute('href', video);
      titleLink.setAttribute('href', video);
      slot(card, 'thumb').setAttribute('src', thumbnailUrl(item.slug));
      slot(card, 'thumb').setAttribute('alt', plainText(typeof item.title === 'string' ? item.title : ''));
      setMarked(slot(card, 'title'), title);
      if (Number.isInteger(item.durationSec) && item.durationSec >= 0) {
        slot(card, 'duration').textContent = timestamp(item.durationSec);
      } else {
        slot(card, 'duration').remove();
      }
      var excerpt = highlighted(item, 'excerpt');
      if (excerpt === '') {
        slot(card, 'excerpt').remove();
      } else {
        setMarked(slot(card, 'excerpt'), excerpt);
      }
      var tags = (Array.isArray(item.tags) ? item.tags : []).filter(function (tag) {
        return typeof tag === 'string' && tag.trim() !== '';
      }).slice(0, TAGS_SHOWN);
      var tagBox = slot(card, 'tags');
      tags.forEach(function (tag) {
        var badge = document.createElement('span');
        badge.className = tagBox.getAttribute('data-tag-class');
        badge.textContent = tag;
        tagBox.appendChild(badge);
      });
      if (tags.length === 0) {
        tagBox.remove();
      }
      track(thumbLink, item, rank);
      track(titleLink, item, rank);
      var moments = chapterList(item, 'matchedChapters', momentTemplate, true);
      moments.forEach(function (moment) {
        slot(card, 'moments').appendChild(moment.entry);
        track(moment.link, item, rank);
      });
      if (moments.length === 0) {
        slot(card, 'moments-box').remove();
      }
      var chapters = chapterList(item, 'chapters', chapterTemplate, false);
      chapters.forEach(function (chapter) {
        slot(card, 'chapters').appendChild(chapter.entry);
      });
      if (chapters.length === 0) {
        slot(card, 'chapters-box').remove();
      } else {
        slot(card, 'chapters-label').textContent = chapters.length === 1 ? texts['chapters-one'] : fillIn(texts['chapters-many'], '{count}', String(chapters.length));
      }
      return card;
    }

    function appendCards(items, first) {
      items.forEach(function (item, index) {
        if (videoUrl(item && item.slug) === '') {
          logSearchProblem('a lecture without a usable slug was left out', item && item.slug);
          return;
        }
        results.appendChild(lectureCard(item, first + index));
      });
    }

    function hideStatus() {
      loading.hidden = true;
      failure.hidden = true;
      none.hidden = true;
    }

    function arrived(answer, offset) {
      moreButton.disabled = false;
      moreButton.textContent = moreLabel;
      loading.hidden = true;
      if (offset === 0) {
        results.textContent = '';
        state.items = [];
      }
      appendCards(answer.results, state.items.length);
      state.items = state.items.concat(answer.results);
      state.total = answer.results.length === 0 ? state.items.length : Math.max(state.items.length, Number.isInteger(answer.total) ? answer.total : state.items.length);
      var hasMore = state.items.length < state.total;
      results.hidden = state.items.length === 0;
      browse.more.hidden = !hasMore;
      if (state.items.length === 0) {
        page.querySelector('[data-search-none-title]').textContent = fillIn(texts['none-title'], '{query}', state.query);
        page.querySelector('[data-search-none-hint]').textContent = texts['none-hint'];
        none.hidden = false;
        browse.count.textContent = '';
        return;
      }
      browse.count.textContent = searchCountText(state.items.length, hasMore, words);
    }

    function failed(error, offset) {
      logSearchProblem('the lecture search failed', error);
      moreButton.disabled = false;
      moreButton.textContent = moreLabel;
      loading.hidden = true;
      failure.textContent = texts.failed;
      failure.hidden = false;
      if (offset === 0) {
        results.textContent = '';
        results.hidden = true;
        browse.more.hidden = true;
        browse.count.textContent = '';
      }
    }

    function run(offset) {
      if (state.controller) {
        state.controller.abort();
      }
      var controller = new AbortController();
      state.controller = controller;
      state.id += 1;
      var id = state.id;
      hideStatus();
      if (offset === 0) {
        results.hidden = true;
        browse.more.hidden = true;
        browse.count.textContent = '';
        page.querySelector('[data-search-loading-text]').textContent = texts.searching;
        loading.hidden = false;
      } else {
        moreButton.disabled = true;
        moreButton.textContent = texts['loading-more'];
      }
      fetchJson(lectureSearchUrl(state.query, state.language, offset), SEARCH_TIMEOUT_MS, controller)
        .then(searchData)
        .then(function (answer) {
          if (id === state.id) {
            arrived(answer, offset);
          }
        })
        .catch(function (error) {
          if (id === state.id) {
            failed(error, offset);
          }
        });
    }

    return {
      active: function () {
        return state.active;
      },
      start: function (query, language) {
        state.active = true;
        state.query = query;
        state.language = language;
        browse.list.hidden = true;
        run(0);
      },
      more: function () {
        run(state.items.length);
      },
      stop: function () {
        if (!state.active) {
          return;
        }
        state.active = false;
        state.id += 1;
        if (state.controller) {
          state.controller.abort();
        }
        hideStatus();
        results.textContent = '';
        results.hidden = true;
        moreButton.disabled = false;
        moreButton.textContent = moreLabel;
        browse.list.hidden = false;
      },
    };
  }

  // The Lectures page (domains/content/site/LecturesPage.razor) writes every card, the newest 24 shown, and its search box, filter and "Load more" hidden.
  // Here: show the controls, then show and hide cards by language and count. The sentence and the button classes are the page's
  // (data-count-text, data-active-class, data-idle-class). With text in the search box (or ?q=) the cards are left and the API's
  // results are shown (createLectureSearch); an empty box is the browse view again.
  function setUpLecturesPage() {
    var page = document.querySelector('main[data-lectures]');
    if (!page) {
      return;
    }

    var cards = page.querySelectorAll('[data-lecture]');
    var groups = Array.prototype.map.call(cards, function (card) {
      return card.getAttribute('data-language');
    });
    var buttons = page.querySelectorAll('[data-lecture-language]');
    var more = page.querySelector('[data-lecture-more]');
    var countLine = page.querySelector('[data-lecture-count]');
    var countText = page.getAttribute('data-count-text');
    var activeClass = page.getAttribute('data-active-class');
    var idleClass = page.getAttribute('data-idle-class');
    var pageSize = parseInt(page.getAttribute('data-page-size'), 10);
    var search = createLectureSearch(page, { list: page.querySelector('[data-lecture-browse]'), more: more, count: countLine });
    var searchBox = page.querySelector('[data-lecture-search-box]');
    var input = searchBox.querySelector('input[name="q"]');
    var language = '';
    var count = pageSize;
    var typing = null;

    function swapClasses(button, remove, add) {
      remove.split(' ').forEach(function (name) {
        button.classList.remove(name);
      });
      add.split(' ').forEach(function (name) {
        button.classList.add(name);
      });
    }

    function markButtons() {
      buttons.forEach(function (button) {
        var chosen = button.getAttribute('data-lecture-language') === language;
        swapClasses(button, chosen ? idleClass : activeClass, chosen ? activeClass : idleClass);
        button.setAttribute('aria-pressed', chosen ? 'true' : 'false');
      });
    }

    function render() {
      var result = lecturesToShow(groups, language, count);
      var visible = {};
      result.show.forEach(function (index) {
        visible[index] = true;
      });
      cards.forEach(function (card, index) {
        card.hidden = !visible[index];
      });
      var shown = fillIn(countText, '{shown}', String(result.show.length));
      countLine.textContent = fillIn(shown, '{total}', String(result.total));
      more.hidden = result.show.length >= result.total;
      markButtons();
    }

    // The text of the box has changed, or the language: search, or go back to browsing when the box is empty.
    function refresh() {
      var query = input.value.trim();
      if (query === '') {
        search.stop();
        count = pageSize;
        render();
        return;
      }
      markButtons();
      search.start(query, language);
    }

    buttons.forEach(function (button) {
      button.addEventListener('click', function () {
        language = button.getAttribute('data-lecture-language');
        count = pageSize;
        if (search.active()) {
          refresh();
        } else {
          render();
        }
      });
    });
    more.querySelector('button').addEventListener('click', function () {
      if (search.active()) {
        search.more();
        return;
      }
      count += pageSize;
      render();
    });
    input.addEventListener('input', function () {
      clearTimeout(typing);
      typing = setTimeout(refresh, SEARCH_DEBOUNCE_MS);
    });

    input.value = readQuery(location.search);
    searchBox.hidden = false;
    page.querySelector('[data-lecture-filter]').hidden = false;
    refresh();
  }

  function setUpMenu() {
    var panel = document.querySelector('[data-menu-panel]');
    var overlay = document.querySelector('[data-menu-overlay]');
    var menuButton = document.querySelector('[data-menu-toggle]');
    if (!panel || !overlay || !menuButton) {
      return;
    }

    var icons = menuButton.querySelectorAll('[data-menu-icon]');

    function setMenu(open) {
      if (open) {
        panel.classList.add('translate-x-0');
        panel.classList.remove('-translate-x-full');
        overlay.classList.remove('hidden');
        icons[0].classList.add('hidden');
        icons[1].classList.remove('hidden');
      } else {
        panel.classList.add('-translate-x-full');
        panel.classList.remove('translate-x-0');
        overlay.classList.add('hidden');
        icons[0].classList.remove('hidden');
        icons[1].classList.add('hidden');
      }
      menuButton.setAttribute('aria-expanded', open ? 'true' : 'false');
    }

    menuButton.addEventListener('click', function () {
      setMenu(panel.classList.contains('-translate-x-full'));
    });
    overlay.addEventListener('click', function () {
      setMenu(false);
    });
    panel.querySelector('[data-menu-close]').addEventListener('click', function () {
      setMenu(false);
    });
    panel.querySelectorAll('a').forEach(function (link) {
      link.addEventListener('click', function () {
        setMenu(false);
      });
    });

    // One category is open at a time, as on the present website.
    var categoryButtons = panel.querySelectorAll('[data-category-toggle]');

    function setCategory(button, open) {
      var list = panel.querySelector('[data-subcategories="' + CSS.escape(button.getAttribute('data-category-toggle')) + '"]');
      var arrow = button.querySelector('svg');
      if (open) {
        list.classList.remove('hidden');
        arrow.classList.add('rotate-180');
      } else {
        list.classList.add('hidden');
        arrow.classList.remove('rotate-180');
      }
      button.setAttribute('aria-label', open ? 'Collapse' : 'Expand');
    }

    categoryButtons.forEach(function (button) {
      button.addEventListener('click', function () {
        var open = button.getAttribute('aria-label') === 'Expand';
        categoryButtons.forEach(function (other) {
          setCategory(other, false);
        });
        setCategory(button, open);
      });
    });
  }

  // The theme switch and the menu come first, and each page's own setup is guarded: one that throws is reported and the rest still run.
  attempt('theme switch', setUpTheme, reportToConsole);
  attempt('menu', setUpMenu, reportToConsole);
  attempt('publications page', setUpPublicationsPage, reportToConsole);
  attempt('home page category cards', setUpHomeCategories, reportToConsole);
  attempt('home page search', setUpArticleSearch, reportToConsole);
  attempt('article list filters', setUpArticleFiltersPage, reportToConsole);
  attempt('article list search', setUpArticleListSearchPage, reportToConsole);
  attempt('lectures page', setUpLecturesPage, reportToConsole);
  attempt('home page videos', setUpHomeVideos, reportToConsole);
})();
