/* Change of Venue landing page renderer. Reads window.COV_CONTENT from content-data.js. */
(function () {
  "use strict";

  var THEME_LABELS = { "dive-bar": "Dive Bar", "theater": "Theater", "club": "Club" };
  var STATUS_LABELS = { scheduled: "Scheduled", cancelled: "Cancelled", postponed: "Postponed" };
  var CHANNEL_LABELS = { stable: "Stable", beta: "Beta", nightly: "Nightly" };
  var PLATFORM_LABELS = { linux: "Linux", windows: "Windows" };

  function node(tag, options) {
    var element = document.createElement(tag);
    if (!options) {
      return element;
    }
    Object.keys(options).forEach(function (key) {
      var value = options[key];
      if (value === undefined || value === null) {
        return;
      }
      if (key === "text") {
        element.textContent = value;
      } else if (key === "className") {
        element.className = value;
      } else {
        element.setAttribute(key, String(value));
      }
    });
    return element;
  }

  function platformLabel(platform) {
    return PLATFORM_LABELS[platform] || platform;
  }

  function formatLocal(date) {
    try {
      return new Intl.DateTimeFormat(undefined, {
        weekday: "short",
        year: "numeric",
        month: "short",
        day: "numeric",
        hour: "2-digit",
        minute: "2-digit",
        timeZoneName: "short"
      }).format(date);
    } catch (error) {
      return date.toISOString().replace("T", " ").replace(/\.\d+Z$/, " UTC");
    }
  }

  function formatUtc(date) {
    try {
      return new Intl.DateTimeFormat("en-GB", {
        weekday: "short",
        year: "numeric",
        month: "short",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit",
        hourCycle: "h23",
        timeZone: "UTC"
      }).format(date) + " UTC";
    } catch (error) {
      return date.toISOString().replace("T", " ").replace(/\.\d+Z$/, " UTC");
    }
  }

  function formatDuration(minutes) {
    var hours = Math.floor(minutes / 60);
    var rest = minutes % 60;
    if (hours && rest) {
      return hours + " h " + rest + " min";
    }
    if (hours) {
      return hours + " h";
    }
    return rest + " min";
  }

  function formatBytes(bytes) {
    if (bytes >= 1024 * 1024) {
      return (bytes / (1024 * 1024)).toFixed(1) + " MB";
    }
    if (bytes >= 1024) {
      return Math.round(bytes / 1024) + " KB";
    }
    return bytes + " bytes";
  }

  function emptyState(title, message, action) {
    var box = node("div", { className: "empty-state" });
    box.appendChild(node("h3", { text: title }));
    box.appendChild(node("p", { text: message }));
    if (action) {
      var row = node("p");
      row.appendChild(node("a", { className: "btn btn-secondary", href: action.href, text: action.text }));
      box.appendChild(row);
    }
    return box;
  }

  function renderShowTime(show) {
    var block = node("div", { className: "time-block" });
    var start = new Date(show.startTime);
    var valid = !Number.isNaN(start.getTime());

    var localRow = node("div", { className: "time-row" });
    localRow.appendChild(node("span", { className: "time-label", text: "Local" }));
    localRow.appendChild(node("time", {
      className: "time-local",
      datetime: show.startTime,
      text: valid ? formatLocal(start) : show.startTime
    }));

    var utcRow = node("div", { className: "time-row" });
    utcRow.appendChild(node("span", { className: "time-label", text: "UTC" }));
    utcRow.appendChild(node("time", {
      className: "time-utc",
      datetime: show.startTime,
      text: valid ? formatUtc(start) : show.startTime
    }));

    block.appendChild(localRow);
    block.appendChild(utcRow);

    if (valid && Number.isInteger(show.durationMinutes) && show.durationMinutes > 0) {
      var end = new Date(start.getTime() + show.durationMinutes * 60000);
      block.appendChild(node("span", {
        className: "time-end",
        text: "Runs " + formatDuration(show.durationMinutes) +
          " · ends " + formatLocal(end) + " (" + formatUtc(end) + ")"
      }));
    }
    return block;
  }

  function renderShow(show) {
    var card = node("article", { className: "card show-card" });
    card.appendChild(node("img", {
      className: "card-media",
      src: show.artwork,
      alt: "Artwork for " + show.title + " at " + show.venue,
      width: "640",
      height: "400",
      loading: "lazy",
      decoding: "async"
    }));

    var body = node("div", { className: "card-body" });
    var badges = node("div", { className: "badges" });
    if (show.illustrative) {
      badges.appendChild(node("span", { className: "badge badge-sample", text: "Illustrative sample" }));
    }
    if (show.status && show.status !== "scheduled") {
      badges.appendChild(node("span", { className: "badge", text: STATUS_LABELS[show.status] || show.status }));
    }
    if (show.promotionLabel) {
      badges.appendChild(node("span", { className: "badge badge-promo", text: show.promotionLabel }));
    }
    if (badges.childNodes.length) {
      body.appendChild(badges);
    }

    body.appendChild(node("h3", { text: show.title }));
    body.appendChild(node("p", {
      className: "meta",
      text: "With " + (Array.isArray(show.performers) ? show.performers.join(", ") : "")
    }));
    body.appendChild(node("p", {
      className: "meta",
      text: show.venue + " · " + (THEME_LABELS[show.theme] || show.theme)
    }));
    body.appendChild(renderShowTime(show));
    body.appendChild(node("p", { className: "show-description", text: show.description }));

    if (show.promotionDisclosure) {
      body.appendChild(node("p", {
        className: "disclosure",
        text: "Promotion disclosure: " + show.promotionDisclosure
      }));
    }

    var actions = node("div", { className: "card-actions" });
    var external = /^https?:\/\//i.test(show.joinUrl);
    actions.appendChild(node("a", {
      className: "btn btn-primary",
      href: show.joinUrl,
      text: external ? "Join / ticket" : "How to join"
    }));
    body.appendChild(actions);

    card.appendChild(body);
    return card;
  }

  function renderShows(shows) {
    var container = document.getElementById("show-list");
    if (!container) {
      return;
    }
    container.replaceChildren();
    if (!shows) {
      container.appendChild(emptyState(
        "Show schedule unavailable",
        "The published schedule could not be loaded. Try reloading the page."
      ));
      return;
    }
    if (shows.length === 0) {
      container.appendChild(emptyState(
        "No upcoming shows",
        "No shows are scheduled right now. New listings will appear here when they are published."
      ));
      return;
    }

    shows.slice().sort(function (a, b) {
      return Date.parse(a.startTime) - Date.parse(b.startTime);
    }).forEach(function (show) {
      container.appendChild(renderShow(show));
    });
  }

  function latestBuilds(builds) {
    var latest = new Map();
    builds.forEach(function (build) {
      var key = build.platform + "/" + build.arch;
      var previous = latest.get(key);
      if (!previous || Date.parse(build.releaseDate) > Date.parse(previous.releaseDate)) {
        latest.set(key, build);
      }
    });
    return new Set(Array.from(latest.values()));
  }

  function metaItem(label, value) {
    var item = node("li");
    item.appendChild(node("strong", { text: label + ": " }));
    item.appendChild(document.createTextNode(value));
    return item;
  }

  function renderBuild(build, isLatest) {
    var card = node("article", { className: "build-card" });

    var head = node("div", { className: "build-head" });
    var titleWrap = node("div");
    titleWrap.appendChild(node("h3", { text: "Change of Venue " + build.version }));
    var badges = node("div", { className: "badges" });
    if (isLatest) {
      badges.appendChild(node("span", {
        className: "badge badge-latest",
        text: "Latest for " + platformLabel(build.platform)
      }));
    }
    badges.appendChild(node("span", {
      className: "badge badge-channel",
      text: CHANNEL_LABELS[build.channel] || build.channel
    }));
    titleWrap.appendChild(badges);
    head.appendChild(titleWrap);
    card.appendChild(head);

    var meta = node("ul", { className: "build-meta" });
    meta.appendChild(metaItem("Platform", platformLabel(build.platform) + " " + build.arch));
    var released = node("li");
    released.appendChild(node("strong", { text: "Released: " }));
    released.appendChild(node("time", { datetime: build.releaseDate, text: build.releaseDate }));
    meta.appendChild(released);
    meta.appendChild(metaItem("Size", formatBytes(build.sizeBytes)));
    card.appendChild(meta);

    card.appendChild(node("p", { className: "build-notes", text: build.notes }));

    var checksumRow = node("div", { className: "checksum-row" });
    checksumRow.appendChild(node("span", { className: "checksum-label", text: "SHA-256 checksum" }));
    checksumRow.appendChild(node("code", { className: "checksum", text: build.sha256 }));
    card.appendChild(checksumRow);

    var actions = node("div", { className: "build-actions" });
    var external = /^https?:\/\//i.test(build.url);
    var download = node("a", {
      className: "btn btn-primary",
      href: build.url,
      text: "Download for " + platformLabel(build.platform)
    });
    if (!external) {
      download.setAttribute("download", "");
    }
    actions.appendChild(download);
    card.appendChild(actions);

    return card;
  }

  function renderBuilds(builds) {
    var container = document.getElementById("build-list");
    if (!container) {
      return;
    }
    container.replaceChildren();
    if (!builds) {
      container.appendChild(emptyState(
        "Download list unavailable",
        "The published build list could not be loaded. Try reloading the page."
      ));
      return;
    }
    if (builds.length === 0) {
      container.appendChild(emptyState(
        "No public builds published yet",
        "Release artifacts are added here once a build is published. Until then, you can build and run the game from source.",
        { href: "help.html#building", text: "Build from source" }
      ));
      return;
    }

    var sorted = builds.slice().sort(function (a, b) {
      var byDate = Date.parse(b.releaseDate) - Date.parse(a.releaseDate);
      if (byDate !== 0) {
        return byDate;
      }
      return String(b.version).localeCompare(String(a.version), undefined, { numeric: true });
    });
    var latest = latestBuilds(sorted);
    sorted.forEach(function (build) {
      container.appendChild(renderBuild(build, latest.has(build)));
    });
  }

  function renderAll() {
    var content = window.COV_CONTENT;
    if (!content || typeof content !== "object" || content.schemaVersion !== 1) {
      renderShows(null);
      renderBuilds(null);
      return;
    }
    renderShows(Array.isArray(content.shows) ? content.shows : null);
    renderBuilds(Array.isArray(content.builds) ? content.builds : null);
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", renderAll);
  } else {
    renderAll();
  }
})();
