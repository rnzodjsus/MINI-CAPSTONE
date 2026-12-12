(function () {
    'use strict';

    var widget = document.getElementById('chatWidget');
    if (!widget) return;

    var toggleBtn = document.getElementById('chatWidgetToggle');
    var panel = document.getElementById('chatWidgetPanel');
    var closeBtn = document.getElementById('chatWidgetClose');
    var backBtn = document.getElementById('chatWidgetBack');
    var listEl = document.getElementById('chatWidgetList');
    var threadEl = document.getElementById('chatWidgetThread');
    var messagesEl = document.getElementById('chatWidgetMessages');
    var titleEl = document.getElementById('chatWidgetTitle');
    var subtitleEl = document.getElementById('chatWidgetSubtitle');
    var errorEl = document.getElementById('chatWidgetError');
    var form = document.getElementById('chatWidgetForm');
    var input = document.getElementById('chatWidgetInput');
    var sendBtn = document.getElementById('chatWidgetSend');
    var fileInput = document.getElementById('chatWidgetFile');
    var attachBtn = document.getElementById('chatWidgetAttach');
    var previewEl = document.getElementById('chatWidgetPreview');
    var previewImg = document.getElementById('chatWidgetPreviewImg');
    var previewName = document.getElementById('chatWidgetPreviewName');
    var previewRemove = document.getElementById('chatWidgetPreviewRemove');
    var badgeEl = document.getElementById('chatBadge');
    var avatarIcon = document.getElementById('chatWidgetAvatarIcon');
    var tokenInput = document.querySelector('#chatWidgetAntiForgery input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : '';
    var isSupport = widget.dataset.support === 'true';
    var defaultTitle = titleEl.textContent;
    var defaultSubtitle = subtitleEl.textContent;
    var maxAttachmentBytes = 10 * 1024 * 1024;

    var participants = [];
    var selected = null;
    var lastId = 0;
    var renderedIds = new Set();
    var pendingFile = null;
    var previewUrl = null;
    var sending = false;
    var opened = false;
    var threadTimer = null;
    var listTimer = null;
    var errorTimer = null;

    function loadList() {
        return fetch('/Home/ChatList', { headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (res) { return res.ok ? res.json() : []; })
            .then(function (data) {
                participants = Array.isArray(data) ? data : [];
                renderList();
                updateBadge();
            })
            .catch(function () {
                listEl.innerHTML = '';
                var note = document.createElement('div');
                note.className = 'chat-widget-placeholder';
                note.textContent = 'Chat is unavailable right now. Please try again.';
                listEl.appendChild(note);
            });
    }

    function updateBadge() {
        if (!badgeEl) return;
        var total = participants.reduce(function (sum, p) { return sum + (p.unreadCount || 0); }, 0);
        badgeEl.textContent = total > 99 ? '99+' : String(total);
        badgeEl.classList.toggle('d-none', total === 0);
    }

    function snippetFor(p) {
        if (!p.lastMessage || p.lastMessage === 'No messages yet') return 'No messages yet';
        return p.lastMessage;
    }

    function renderList() {
        listEl.innerHTML = '';
        if (!participants.length) {
            var empty = document.createElement('div');
            empty.className = 'chat-widget-placeholder';
            empty.textContent = isSupport ? 'No customer conversations yet.' : 'No contacts yet. Staff and your Lokomove riders will appear here.';
            listEl.appendChild(empty);
            return;
        }

        participants.forEach(function (p) {
            var row = document.createElement('button');
            row.type = 'button';
            row.className = 'chat-widget-row' + (selected && selected.userId === p.userId ? ' active' : '');
            row.setAttribute('role', 'listitem');

            var avatar = document.createElement('span');
            avatar.className = 'chat-widget-row-avatar';
            avatar.textContent = (p.fullName || '?').trim().charAt(0).toUpperCase();

            var main = document.createElement('span');
            main.className = 'chat-widget-row-main';
            var name = document.createElement('span');
            name.className = 'chat-widget-row-name';
            name.textContent = p.fullName;
            if (p.roleChip) {
                var chip = document.createElement('span');
                chip.className = 'chat-widget-role ' + (p.roleChipClass || '');
                chip.textContent = p.roleChip;
                name.appendChild(document.createTextNode(' '));
                name.appendChild(chip);
            }
            var snippet = document.createElement('span');
            snippet.className = 'chat-widget-row-snippet';
            snippet.textContent = snippetFor(p);
            main.appendChild(name);
            main.appendChild(snippet);

            var meta = document.createElement('span');
            meta.className = 'chat-widget-row-meta';
            var time = document.createElement('span');
            time.className = 'chat-widget-row-time';
            time.textContent = p.lastMessage === 'No messages yet' ? '' : (p.lastMessageAt || '');
            meta.appendChild(time);
            if (p.unreadCount > 0) {
                var unread = document.createElement('span');
                unread.className = 'chat-widget-row-unread';
                unread.textContent = p.unreadCount > 99 ? '99+' : String(p.unreadCount);
                meta.appendChild(unread);
            }

            row.appendChild(avatar);
            row.appendChild(main);
            row.appendChild(meta);
            row.addEventListener('click', function () { openThread(p); });
            listEl.appendChild(row);
        });
    }

    function showList() {
        selected = null;
        threadEl.classList.add('d-none');
        listEl.classList.remove('d-none');
        backBtn.classList.add('d-none');
        titleEl.textContent = defaultTitle;
        subtitleEl.textContent = defaultSubtitle;
        stopThreadPolling();
        loadList();
        startListPolling();
    }

    function openThread(p) {
        selected = p;
        lastId = 0;
        renderedIds = new Set();
        messagesEl.innerHTML = '';
        errorEl.classList.add('d-none');
        clearAttachment();
        input.value = '';
        autoSize();

        listEl.classList.add('d-none');
        threadEl.classList.remove('d-none');
        backBtn.classList.remove('d-none');
        titleEl.textContent = p.fullName;
        subtitleEl.textContent = p.roleLabel || (isSupport ? 'Customer' : 'AMR Tech Hub support');
        if (avatarIcon) avatarIcon.className = 'bi ' + (p.role === 'Courier' ? 'bi-scooter' : 'bi-headset');

        stopListPolling();
        loadThread();
        startThreadPolling();
        input.focus();
    }

    function loadThread() {
        if (!selected) return Promise.resolve();
        var userId = selected.userId;
        return fetch('/Home/ChatUpdates?userId=' + encodeURIComponent(userId) + '&afterId=' + lastId, { headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (res) { return res.ok ? res.json() : []; })
            .then(function (messages) {
                if (!selected || selected.userId !== userId || !Array.isArray(messages) || !messages.length) return;
                var nearBottom = messagesEl.scrollHeight - messagesEl.scrollTop - messagesEl.clientHeight < 120;
                messages.forEach(appendMessage);
                if (nearBottom) scrollBottom();
                loadListSoon();
            })
            .catch(function () { });
    }

    var linkPattern = /((?:https?:\/\/|\/Home\/)[^\s]+)/g;

    function linkifyInto(container, text) {
        var lastIndex = 0;
        var match;
        linkPattern.lastIndex = 0;
        while ((match = linkPattern.exec(text)) !== null) {
            var trimmed = match[0].replace(/[.,;:!?)\]]+$/, '');
            var trailing = match[0].slice(trimmed.length);
            if (match.index > lastIndex) container.appendChild(document.createTextNode(text.slice(lastIndex, match.index)));
            var link = document.createElement('a');
            link.href = trimmed;
            link.textContent = trimmed;
            link.rel = 'noopener';
            if (/^https?:/i.test(trimmed)) link.target = '_blank';
            container.appendChild(link);
            if (trailing) container.appendChild(document.createTextNode(trailing));
            lastIndex = match.index + match[0].length;
        }
        if (lastIndex < text.length) container.appendChild(document.createTextNode(text.slice(lastIndex)));
    }

    function appendMessage(m) {
        if (m.messageId && renderedIds.has(m.messageId)) return;
        if (m.messageId) renderedIds.add(m.messageId);

        var empty = messagesEl.querySelector('.chat-widget-empty');
        if (empty) empty.remove();

        var row = document.createElement('div');
        row.className = 'chat-widget-msg' + (m.isMine ? ' mine' : '');

        var bubble = document.createElement('div');
        bubble.className = 'chat-widget-bubble';

        if (!m.isMine && (m.senderName || m.senderRoleChip)) {
            var sender = document.createElement('div');
            sender.className = 'chat-widget-bubble-sender';
            if (m.senderName) sender.appendChild(document.createTextNode(m.senderName));
            if (m.senderRoleChip) {
                var chip = document.createElement('span');
                chip.className = 'chat-widget-role ' + (m.senderRoleChipClass || '');
                chip.textContent = m.senderRoleChip;
                sender.appendChild(chip);
            }
            bubble.appendChild(sender);
        }

        if (m.attachmentId && m.attachmentType && m.attachmentType.indexOf('image/') === 0) {
            var link = document.createElement('a');
            link.href = '/Home/ChatAttachment/' + m.attachmentId;
            link.target = '_blank';
            link.rel = 'noopener';
            var img = document.createElement('img');
            img.className = 'chat-widget-img';
            img.src = link.href;
            img.alt = m.attachmentName || 'Photo';
            img.loading = 'lazy';
            link.appendChild(img);
            bubble.appendChild(link);
        }

        if (m.messageText) {
            var text = document.createElement('div');
            text.className = 'chat-widget-bubble-text';
            linkifyInto(text, m.messageText);
            bubble.appendChild(text);
        }

        var time = document.createElement('div');
        time.className = 'chat-widget-bubble-time';
        time.textContent = m.sentAt || '';
        bubble.appendChild(time);

        row.appendChild(bubble);
        messagesEl.appendChild(row);
        if (m.messageId > lastId) lastId = m.messageId;
    }

    function scrollBottom() {
        messagesEl.scrollTop = messagesEl.scrollHeight;
    }

    function showError(message) {
        if (!errorEl) return;
        errorEl.textContent = message;
        errorEl.classList.remove('d-none');
        clearTimeout(errorTimer);
        errorTimer = setTimeout(function () { errorEl.classList.add('d-none'); }, 5000);
    }

    function autoSize() {
        input.style.height = 'auto';
        input.style.height = Math.min(input.scrollHeight, 96) + 'px';
    }

    function setAttachment(file) {
        clearAttachment();
        pendingFile = file;
        previewUrl = URL.createObjectURL(file);
        previewImg.src = previewUrl;
        previewName.textContent = file.name;
        previewEl.classList.remove('d-none');
    }

    function clearAttachment() {
        pendingFile = null;
        if (previewUrl) {
            URL.revokeObjectURL(previewUrl);
            previewUrl = null;
        }
        previewImg.removeAttribute('src');
        previewName.textContent = '';
        previewEl.classList.add('d-none');
        fileInput.value = '';
    }

    function sendMessage() {
        if (sending || !selected) return;
        var text = input.value.trim();
        if (!text && !pendingFile) return;

        sending = true;
        sendBtn.disabled = true;

        var data = new FormData();
        data.set('recipientUserId', String(selected.userId));
        data.set('messageText', text);
        if (pendingFile) data.set('attachment', pendingFile);

        fetch('/Home/SendMessageAjax', {
            method: 'POST',
            headers: { 'RequestVerificationToken': token, 'X-Requested-With': 'XMLHttpRequest' },
            body: data
        })
            .then(function (res) { return res.json().then(function (body) { return { ok: res.ok, body: body }; }); })
            .then(function (result) {
                if (!result.ok || !result.body || !result.body.success) {
                    showError((result.body && result.body.message) || 'Message not sent. Please try again.');
                    return;
                }
                appendMessage({
                    messageId: result.body.messageId,
                    messageText: result.body.messageText,
                    sentAt: result.body.sentAt,
                    isMine: true,
                    attachmentId: result.body.attachmentId,
                    attachmentName: result.body.attachmentName,
                    attachmentType: result.body.attachmentType
                });
                input.value = '';
                clearAttachment();
                autoSize();
                scrollBottom();
                loadListSoon();
            })
            .catch(function () { showError('Message not sent. Please try again.'); })
            .then(function () {
                sending = false;
                sendBtn.disabled = false;
                input.focus();
            });
    }

    function startThreadPolling() {
        stopThreadPolling();
        threadTimer = setInterval(function () {
            if (!opened || document.hidden) return;
            if (threadEl.classList.contains('d-none')) return;
            loadThread();
        }, 5000);
    }

    function stopThreadPolling() {
        if (threadTimer) { clearInterval(threadTimer); threadTimer = null; }
    }

    function startListPolling() {
        stopListPolling();
        listTimer = setInterval(function () {
            if (!opened || document.hidden) return;
            if (!listEl.classList.contains('d-none')) loadList();
        }, 15000);
    }

    function stopListPolling() {
        if (listTimer) { clearInterval(listTimer); listTimer = null; }
    }

    var listSoonTimer = null;
    function loadListSoon() {
        clearTimeout(listSoonTimer);
        listSoonTimer = setTimeout(function () { loadList(); }, 800);
    }

    function openPanel() {
        opened = true;
        panel.hidden = false;
        widget.classList.add('is-open');
        toggleBtn.setAttribute('aria-expanded', 'true');
        toggleBtn.setAttribute('aria-label', 'Minimize chat');
        loadList();
        if (selected && !threadEl.classList.contains('d-none')) {
            loadThread();
            startThreadPolling();
        } else {
            startListPolling();
        }
    }

    function closePanel() {
        opened = false;
        panel.hidden = true;
        widget.classList.remove('is-open');
        toggleBtn.setAttribute('aria-expanded', 'false');
        toggleBtn.setAttribute('aria-label', 'Open chat');
        stopThreadPolling();
        stopListPolling();
    }

    toggleBtn.addEventListener('click', function () {
        if (opened) closePanel(); else openPanel();
    });
    closeBtn.addEventListener('click', closePanel);
    backBtn.addEventListener('click', showList);

    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape' && opened) closePanel();
    });

    form.addEventListener('submit', function (event) {
        event.preventDefault();
        sendMessage();
    });

    input.addEventListener('input', autoSize);
    input.addEventListener('keydown', function (event) {
        if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
            event.preventDefault();
            sendMessage();
        }
    });

    attachBtn.addEventListener('click', function () { fileInput.click(); });

    fileInput.addEventListener('change', function () {
        var file = fileInput.files && fileInput.files[0];
        if (!file) return;
        var allowed = ['image/jpeg', 'image/png', 'image/gif', 'image/webp'];
        if (allowed.indexOf(file.type) < 0) {
            showError('Only JPG, PNG, GIF, or WEBP photos can be attached.');
            fileInput.value = '';
            return;
        }
        if (file.size > maxAttachmentBytes) {
            showError('Photos must be 10 MB or smaller.');
            fileInput.value = '';
            return;
        }
        errorEl.classList.add('d-none');
        setAttachment(file);
    });

    previewRemove.addEventListener('click', clearAttachment);

    // Live push: bind whenever the layout's SignalR connection becomes available
    // so new messages refresh the list, badge, and open thread without a reload.
    var liveBound = false;
    function bindLiveUpdates() {
        if (liveBound) return;
        var connection = window.amrLiveConnection;
        if (!connection || typeof connection.on !== 'function') return;
        liveBound = true;
        connection.on('chatMessage', function (payload) {
            loadList();
            if (opened && selected && payload && payload.senderUserId === selected.userId &&
                !threadEl.classList.contains('d-none')) {
                loadThread();
            }
        });
    }

    bindLiveUpdates();
    if (!liveBound) {
        var liveWaits = 0;
        var liveTimer = setInterval(function () {
            liveWaits += 1;
            bindLiveUpdates();
            if (liveBound || liveWaits >= 20) clearInterval(liveTimer);
        }, 1000);
    }

    autoSize();
})();
