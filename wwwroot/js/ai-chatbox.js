// ============================================================================
// ai-chatbox.js — Thành phần Chatbox tương tác AJAX cho Trợ lý AI (Admin & Customer),
// hỗ trợ câu hỏi gợi ý nhanh, hiển thị thẻ kết quả/hành động và chống chèn mã độc (XSS).
// ============================================================================

(function () {
    "use strict";

    function formatTime(date) {
        const d = date instanceof Date ? date : new Date();
        return d.toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit" });
    }

    function createEl(tag, className, text) {
        const el = document.createElement(tag);
        if (className) el.className = className;
        if (text !== undefined && text !== null) el.textContent = String(text);
        return el;
    }

    function initSdmsChatbox(root) {
        if (!root || root.dataset.chatReady === "1") return;
        root.dataset.chatReady = "1";

        const endpoint = root.dataset.endpoint;
        const storageKey = root.dataset.storageKey || "sdms_ai_chat";
        const greeting = root.dataset.greeting || "Xin chào! Tôi có thể hỗ trợ gì cho bạn?";
        let suggestions = [];
        try {
            const parsedSuggestions = JSON.parse(root.dataset.suggestions || "[]");
            if (Array.isArray(parsedSuggestions)) suggestions = parsedSuggestions;
        } catch { suggestions = []; }
        let initialTurn = null;
        try {
            initialTurn = root.dataset.initialTurn ? JSON.parse(root.dataset.initialTurn) : null;
        } catch { initialTurn = null; }

        const messagesEl = root.querySelector("[data-chat-messages]");
        const formEl = root.querySelector("[data-chat-form]");
        const inputEl = root.querySelector("[data-chat-input]");
        const sendBtn = root.querySelector("[data-chat-send]");
        const rangeEl = root.querySelector("[data-chat-range]");
        const clearBtn = root.querySelector("[data-chat-clear]");
        const tokenInput = formEl ? formEl.querySelector('input[name="__RequestVerificationToken"]') : null;

        let history = [];
        let sending = false;

        function loadHistory() {
            try {
                const raw = sessionStorage.getItem(storageKey);
                if (raw) {
                    const parsed = JSON.parse(raw);
                    if (Array.isArray(parsed)) history = parsed.slice(-30);
                }
            } catch { history = []; }
        }

        function saveHistory() {
            try {
                sessionStorage.setItem(storageKey, JSON.stringify(history.slice(-30)));
            } catch { }
        }

        function scrollToBottom() {
            if (!messagesEl) return;
            requestAnimationFrame(() => {
                messagesEl.scrollTop = messagesEl.scrollHeight;
            });
        }

        function renderChips(list) {
            if (!Array.isArray(list) || list.length === 0) return null;
            const wrap = createEl("div", "sd-chat-chips");
            list.forEach(q => {
                const btn = createEl("button", "sd-chat-chip", q);
                btn.type = "button";
                btn.addEventListener("click", () => sendQuestion(q));
                wrap.appendChild(btn);
            });
            return wrap;
        }

        function appendUserBubble(text, time) {
            const row = createEl("div", "sd-chat-row sd-chat-row-user");
            const bubble = createEl("div", "sd-chat-bubble sd-chat-bubble-user");
            bubble.appendChild(createEl("div", "sd-chat-text", text));
            bubble.appendChild(createEl("div", "sd-chat-meta", time || formatTime()));
            row.appendChild(bubble);
            messagesEl.appendChild(row);
        }

        function appendBotWelcome() {
            const row = createEl("div", "sd-chat-row sd-chat-row-bot");
            const avatar = createEl("div", "sd-chat-avatar");
            avatar.innerHTML = '<i class="fas fa-robot" aria-hidden="true"></i>';
            const bubble = createEl("div", "sd-chat-bubble sd-chat-bubble-bot");
            bubble.appendChild(createEl("div", "sd-chat-text", greeting));
            const chips = renderChips(suggestions);
            if (chips) bubble.appendChild(chips);
            row.appendChild(avatar);
            row.appendChild(bubble);
            messagesEl.appendChild(row);
        }

        function appendBotAnswer(ans) {
            const row = createEl("div", "sd-chat-row sd-chat-row-bot");
            const avatar = createEl("div", "sd-chat-avatar");
            avatar.innerHTML = '<i class="fas fa-robot" aria-hidden="true"></i>';
            const bubble = createEl("div", "sd-chat-bubble sd-chat-bubble-bot");

            // Top badges
            const top = createEl("div", "sd-chat-bot-head");
            const badgeCls = ans.isMutationRefused ? "sd-chat-badge sd-chat-badge-danger"
                : ans.isClarification ? "sd-chat-badge sd-chat-badge-warn"
                : "sd-chat-badge sd-chat-badge-primary";
            if (ans.intentLabel) top.appendChild(createEl("span", badgeCls, ans.intentLabel));
            if (ans.fromDate && ans.toDate) {
                top.appendChild(createEl("span", "sd-chat-period sd-mono", `${ans.fromDate} – ${ans.toDate}`));
            }
            bubble.appendChild(top);

            if (ans.summary) {
                bubble.appendChild(createEl("div", "sd-chat-summary", ans.summary));
            }

            if (Array.isArray(ans.highlights) && ans.highlights.length > 0) {
                const ul = createEl("ul", "sd-chat-list");
                ans.highlights.forEach(item => ul.appendChild(createEl("li", "", item)));
                bubble.appendChild(ul);
            }

            if (Array.isArray(ans.actionLinks) && ans.actionLinks.length > 0) {
                const actions = createEl("div", "sd-chat-actions");
                ans.actionLinks.forEach(link => {
                    if (!link || !link.url) return;
                    const a = createEl("a", "sd-chat-action-btn", link.label || "Mở trang");
                    a.href = link.url;
                    actions.appendChild(a);
                });
                if (actions.childElementCount > 0) bubble.appendChild(actions);
            }

            if (Array.isArray(ans.evidence) && ans.evidence.length > 0) {
                const details = createEl("details", "sd-chat-evidence");
                details.appendChild(createEl("summary", "", `Xem dữ liệu đối chiếu (${ans.evidence.length} mục)`));
                const wrap = createEl("div", "sd-chat-evidence-wrap");
                const tbl = createEl("table", "sd-chat-table");
                const thead = document.createElement("thead");
                const hr = document.createElement("tr");
                ["Nguồn", "Chỉ số", "Giá trị", "Thời gian"].forEach(h => hr.appendChild(createEl("th", "", h)));
                thead.appendChild(hr);
                tbl.appendChild(thead);
                const tbody = document.createElement("tbody");
                ans.evidence.forEach(ev => {
                    const tr = document.createElement("tr");
                    tr.appendChild(createEl("td", "sd-mono", ev.source || ""));
                    tr.appendChild(createEl("td", "", ev.metric || ""));
                    const valTd = createEl("td", "sd-mono");
                    valTd.appendChild(createEl("strong", "", ev.value || ""));
                    tr.appendChild(valTd);
                    tr.appendChild(createEl("td", "", ev.timeWindow || ""));
                    tbody.appendChild(tr);
                });
                tbl.appendChild(tbody);
                wrap.appendChild(tbl);
                details.appendChild(wrap);
                bubble.appendChild(details);
            }

            const followups = renderChips(ans.followUpQuestions);
            if (followups) bubble.appendChild(followups);

            if (ans.generatedAt) {
                bubble.appendChild(createEl("div", "sd-chat-meta", ans.generatedAt));
            }

            row.appendChild(avatar);
            row.appendChild(bubble);
            messagesEl.appendChild(row);
        }

        function appendTyping() {
            const row = createEl("div", "sd-chat-row sd-chat-row-bot sd-chat-typing-row");
            const avatar = createEl("div", "sd-chat-avatar");
            avatar.innerHTML = '<i class="fas fa-robot" aria-hidden="true"></i>';
            const bubble = createEl("div", "sd-chat-bubble sd-chat-bubble-bot sd-chat-typing");
            bubble.innerHTML = '<span></span><span></span><span></span>';
            row.appendChild(avatar);
            row.appendChild(bubble);
            messagesEl.appendChild(row);
            scrollToBottom();
            return row;
        }

        function renderAll() {
            messagesEl.innerHTML = "";
            appendBotWelcome();
            history.forEach(item => {
                if (item.role === "user") appendUserBubble(item.text, item.time);
                else if (item.role === "bot" && item.data) appendBotAnswer(item.data);
            });
            scrollToBottom();
        }

        async function sendQuestion(rawText) {
            const question = (rawText || "").trim();
            if (!question || sending) return;
            sending = true;
            if (sendBtn) sendBtn.disabled = true;
            if (inputEl) inputEl.value = "";

            const nowText = formatTime();
            history.push({ role: "user", text: question, time: nowText });
            saveHistory();
            appendUserBubble(question, nowText);
            const typingEl = appendTyping();

            try {
                const body = new URLSearchParams();
                body.set("question", question);
                if (rangeEl && rangeEl.value) body.set("rangeDays", rangeEl.value);
                if (tokenInput && tokenInput.value) body.set("__RequestVerificationToken", tokenInput.value);

                const res = await fetch(endpoint, {
                    method: "POST",
                    credentials: "same-origin",
                    headers: {
                        "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8",
                        "X-Requested-With": "XMLHttpRequest"
                    },
                    body: body.toString()
                });
                typingEl.remove();

                if (!res.ok) {
                    const errAns = {
                        intentLabel: "Lỗi kết nối",
                        summary: `Không thể truy vấn trợ lý (HTTP ${res.status}). Vui lòng tải lại trang và thử lại.`,
                        isClarification: true,
                        generatedAt: formatTime()
                    };
                    appendBotAnswer(errAns);
                    return;
                }
                const data = await res.json();
                history.push({ role: "bot", data });
                saveHistory();
                appendBotAnswer(data);
            } catch {
                typingEl.remove();
                appendBotAnswer({
                    intentLabel: "Mất kết nối",
                    summary: "Không thể gửi câu hỏi tới máy chủ. Vui lòng kiểm tra kết nối mạng và thử lại.",
                    isClarification: true,
                    generatedAt: formatTime()
                });
            } finally {
                sending = false;
                if (sendBtn) sendBtn.disabled = false;
                scrollToBottom();
                if (inputEl) inputEl.focus();
            }
        }

        if (formEl) {
            formEl.addEventListener("submit", ev => {
                ev.preventDefault();
                sendQuestion(inputEl ? inputEl.value : "");
            });
        }

        if (clearBtn) {
            clearBtn.addEventListener("click", () => {
                history = [];
                saveHistory();
                renderAll();
                if (inputEl) inputEl.focus();
            });
        }

        loadHistory();
        if (initialTurn && initialTurn.question && initialTurn.answer) {
            const last = history[history.length - 1];
            if (!last || last.role !== "bot" || last.data?.generatedAt !== initialTurn.answer.generatedAt) {
                history.push({ role: "user", text: initialTurn.question, time: formatTime() });
                history.push({ role: "bot", data: initialTurn.answer });
                saveHistory();
            }
        }
        renderAll();
    }

    function initFloatingWidgets() {
        document.querySelectorAll("[data-sd-float-chat]").forEach(widget => {
            const toggleBtn = widget.querySelector("[data-float-toggle]");
            const closeBtn = widget.querySelector("[data-float-close]");
            const panel = widget.querySelector("[data-float-panel]");
            const chatRoot = widget.querySelector("[data-sd-chatbox]");
            if (!toggleBtn || !panel) return;

            const setOpen = (open, restoreFocus = false) => {
                panel.hidden = !open;
                toggleBtn.setAttribute("aria-expanded", open ? "true" : "false");
                if (open && chatRoot) {
                    initSdmsChatbox(chatRoot);
                    const inp = chatRoot.querySelector("[data-chat-input]");
                    if (inp) setTimeout(() => inp.focus(), 60);
                } else if (!open && restoreFocus) {
                    toggleBtn.focus();
                }
            };

            toggleBtn.addEventListener("click", () => setOpen(panel.hidden));
            if (closeBtn) closeBtn.addEventListener("click", () => setOpen(false, true));
            document.addEventListener("keydown", e => {
                if (e.key === "Escape" && !panel.hidden) setOpen(false, true);
            });
            document.addEventListener("click", e => {
                if (!panel.hidden && !widget.contains(e.target)) setOpen(false, false);
            });
        });
    }

    document.addEventListener("DOMContentLoaded", () => {
        document.querySelectorAll("[data-sd-chatbox]:not([data-lazy])").forEach(initSdmsChatbox);
        initFloatingWidgets();
    });
})();
