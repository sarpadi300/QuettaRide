(() => {
  const pkt = 5 * 60 * 60 * 1000;
  function quettaDay(shiftMs = 0) {
    const d = new Date(Date.now() + pkt + shiftMs);
    const m = String(d.getUTCMonth() + 1).padStart(2, "0");
    const day = String(d.getUTCDate()).padStart(2, "0");
    return `${d.getUTCFullYear()}-${m}-${day}`;
  }
  const report = document.querySelector("form.report-filter");
  if (report) {
    const start = report.querySelector("input[name=start]");
    const end = report.querySelector("input[name=end]");
    for (const button of report.querySelectorAll("[data-span]")) {
      button.addEventListener("click", () => {
        const today = quettaDay();
        const span = button.dataset.span;
        start.value = span === "month" ? today.slice(0, 8) + "01" : quettaDay(-Number(span) * 86400000);
        end.value = today;
        if (report.requestSubmit) report.requestSubmit();
        else report.submit();
      });
    }
  }

  function csvCell(value) {
    let v = value ?? "";
    if (v.length && "=+-@\t\r".includes(v[0])) v = "'" + v;
    return /[",\n\r]/.test(v) ? `"${v.replaceAll('"', '""')}"` : v;
  }

  for (const root of document.querySelectorAll(".fast-report")) {
    const table = root.querySelector("table");
    const tbody = table.tBodies[0];
    const empty = tbody.querySelector(".fast-empty");
    const headers = [...table.tHead.rows[0].cells];
    const colInputs = [...(table.tHead.rows[1]?.cells ?? [])].map(cell => cell.querySelector("input"));
    const query = root.querySelector(".fast-search input");
    const meta = root.querySelector(".fast-meta");
    const size = root.querySelector(".fast-size select");
    const pager = root.querySelector(".fast-pager");
    const pageLabel = root.querySelector(".fast-page");
    const hay = [...tbody.rows].filter(row => !row.classList.contains("fast-empty")).map(row => ({
      row,
      text: row.textContent.toLowerCase(),
      cols: [...row.cells].map(td => ({
        text: td.textContent.toLowerCase(),
        raw: td.textContent.trim(),
        n: td.dataset.n === undefined ? null : Number(td.dataset.n)
      }))
    }));
    let page = 0;
    let sortCol = -1;
    let sortDir = 1;
    let timer = 0;

    function matched() {
      const term = query.value.trim().toLowerCase();
      const cols = colInputs.map(input => input?.value.trim().toLowerCase() ?? "");
      return hay.filter(item => (!term || item.text.includes(term)) && cols.every((c, i) => !c || item.cols[i]?.text.includes(c)));
    }
    function ordered(items) {
      if (sortCol < 0) return items;
      return items.slice().sort((a, b) => {
        const av = a.cols[sortCol];
        const bv = b.cols[sortCol];
        const cmp = av?.n != null && bv?.n != null && !Number.isNaN(av.n) && !Number.isNaN(bv.n)
          ? av.n - bv.n
          : av.raw.localeCompare(bv.raw, undefined, { numeric: true, sensitivity: "base" });
        return cmp * sortDir || av.raw.localeCompare(bv.raw);
      });
    }
    function draw() {
      const items = ordered(matched());
      const pageSize = Number(size.value) || 0;
      const pages = pageSize ? Math.max(1, Math.ceil(items.length / pageSize)) : 1;
      page = Math.min(page, pages - 1);
      const start = pageSize ? page * pageSize : 0;
      const onPage = new Set((pageSize ? items.slice(start, start + pageSize) : items).map(item => item.row));
      const hit = new Set(items.map(item => item.row));
      const frag = document.createDocumentFragment();
      const rest = sortCol < 0 ? [] : hay.filter(item => !hit.has(item.row));
      for (const item of items.concat(rest)) {
        item.row.classList.toggle("fast-off", !onPage.has(item.row));
        item.row.classList.toggle("fast-hide", !hit.has(item.row));
        frag.appendChild(item.row);
      }
      tbody.appendChild(frag);
      if (empty) {
        empty.hidden = items.length > 0;
        empty.cells[0].textContent = hay.length && !items.length ? "No rows match this filter." : "No matching records.";
      }
      const from = items.length ? start + 1 : 0;
      const to = pageSize ? Math.min(start + pageSize, items.length) : items.length;
      meta.textContent = items.length === hay.length
        ? `${hay.length.toLocaleString()} rows`
        : `${from.toLocaleString()}–${to.toLocaleString()} of ${items.length.toLocaleString()} · ${hay.length.toLocaleString()} total`;
      pager.hidden = !(pageSize && items.length > pageSize);
      pageLabel.textContent = `Page ${page + 1} of ${pages}`;
      headers.forEach((th, i) => th.setAttribute("aria-sort", sortCol === i ? (sortDir > 0 ? "ascending" : "descending") : "none"));
    }
    function queue() {
      clearTimeout(timer);
      timer = setTimeout(() => { page = 0; draw(); }, 40);
    }
    query.addEventListener("input", queue);
    size.addEventListener("change", () => { page = 0; draw(); });
    colInputs.forEach(input => {
      if (!input) return;
      input.addEventListener("click", event => event.stopPropagation());
      input.addEventListener("keydown", event => event.stopPropagation());
      input.addEventListener("input", queue);
    });
    headers.forEach((th, index) => {
      const sort = () => {
        sortDir = sortCol === index ? -sortDir : 1;
        sortCol = index;
        page = 0;
        draw();
      };
      th.addEventListener("click", sort);
      th.addEventListener("keydown", event => {
        if (event.key === "Enter" || event.key === " ") { event.preventDefault(); sort(); }
      });
    });
    pager.querySelector("[data-page=prev]").addEventListener("click", () => { page = Math.max(0, page - 1); draw(); });
    pager.querySelector("[data-page=next]").addEventListener("click", () => { page += 1; draw(); });
    root.querySelector(".fast-export").addEventListener("click", () => {
      const items = ordered(matched());
      const lines = [headers.map(th => csvCell(th.childNodes[0]?.textContent?.trim() || th.textContent.trim()))];
      for (const item of items) lines.push(item.cols.map(col => csvCell(col.raw)));
      const blob = new Blob(["\uFEFF" + lines.map(line => line.join(",")).join("\n")], { type: "text/csv;charset=utf-8" });
      const link = document.createElement("a");
      link.href = URL.createObjectURL(blob);
      link.download = "city-ride-view.csv";
      link.click();
      URL.revokeObjectURL(link.href);
    });
    draw();
  }

  document.addEventListener("keydown", event => {
    if (event.key !== "/" || event.metaKey || event.ctrlKey || event.altKey) return;
    const target = event.target;
    if (target && (target.closest("input, textarea, select, [contenteditable=true]"))) return;
    const box = document.querySelector(".fast-report .fast-search input, form.search input[name=q]");
    if (!box) return;
    event.preventDefault();
    box.focus();
  });
})();
