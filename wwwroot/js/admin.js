const dialog = document.querySelector('#delete-dialog');
const deleteItem = document.querySelector('#delete-item');
let deleteForm;

document.querySelectorAll('[data-delete-title] button').forEach(button => { button.disabled = false; });

document.addEventListener('submit', event => {
    const form = event.target;
    if (form.matches('[data-delete-title]')) {
        event.preventDefault();
        deleteForm = form;
        deleteItem.textContent = form.dataset.deleteTitle;
        dialog.showModal();
    }
});

document.querySelector('#delete-confirm')?.addEventListener('click', () => {
    if (!deleteForm) return;
    const form = deleteForm;
    dialog.close();
    HTMLFormElement.prototype.submit.call(form);
});

dialog?.addEventListener('close', () => { deleteForm = null; });

const editor = document.querySelector('[data-editor]');
let chooseReviewCover;
if (editor) {
    const initial = new URLSearchParams(new FormData(editor)).toString();
    const warnOnLeave = event => {
        if (!editor.querySelector('[name="imageFile"]')?.files.length &&
            new URLSearchParams(new FormData(editor)).toString() === initial) return;
        event.preventDefault();
        event.returnValue = '';
    };
    window.addEventListener('beforeunload', warnOnLeave);
    editor.addEventListener('submit', () => window.removeEventListener('beforeunload', warnOnLeave));

    const reviewModes = document.querySelector('[data-review-modes]');
    if (reviewModes) {
        const workspace = editor.closest('.article-workspace');
        const buttons = reviewModes.querySelectorAll('[data-review-mode]');
        function showMode(mode) {
            workspace.dataset.mode = mode;
            for (const button of buttons) {
                button.setAttribute('aria-pressed', String(button.dataset.reviewMode === mode));
            }
        }
        for (const button of buttons) {
            button.addEventListener('click', () => showMode(button.dataset.reviewMode));
        }
        editor.addEventListener('invalid', () => showMode('edit'), true);
        showMode(Number(editor.elements.namedItem('draftRevision')?.value) > 0 ? 'preview' : 'edit');
        reviewModes.hidden = false;
    }

    document.querySelectorAll('[data-live-edit]').forEach(control => {
        const field = editor.elements.namedItem(control.dataset.liveEdit);
        field.addEventListener('input', () => {
            if (control.value !== field.value) control.value = field.value;
        });
        control.addEventListener('input', () => {
            field.value = control.dataset.liveEdit === 'Title' ? control.value.replace(/[\r\n]+/g, ' ') : control.value;
            field.dispatchEvent(new Event('input', { bubbles: true }));
        });
        control.value = field.value;
    });

    document.querySelectorAll('[data-preview-field]').forEach(output => {
        const field = editor.elements.namedItem(output.dataset.previewField);
        if (!field) return;
        const refresh = () => {
            const hasValue = field.value.trim().length > 0;
            output.textContent = field.value;
            output.hidden = !hasValue;
        };
        field.addEventListener('input', refresh);
        refresh();
    });

    const reviewPanel = document.querySelector('[data-review-panel]');
    const reviewLabel = window.robolabTranslate ?? (text => text);
    const reviewBlocksEl = reviewPanel?.querySelector('[data-review-blocks]');
    const bodyFieldName = reviewPanel?.dataset.bodyField;
    const bodyField = bodyFieldName ? editor.elements.namedItem(bodyFieldName) : null;
    const coverField = editor.elements.namedItem('ImageUrl');
    const coverCaption = editor.elements.namedItem('ImageCaption');
    const coverContent = editor.elements.namedItem('ImageContent');
    const coverWrap = reviewPanel?.querySelector('[data-review-cover-wrap]');
    const coverImage = reviewPanel?.querySelector('[data-review-cover-img]');
    const imgLinePattern = /^!\[(.*)\]\(([^)\s]+)\)$/;

    function parseBlocks(text) {
        const lines = (text || '').replace(/\r\n/g, '\n').split('\n');
        const blocks = [];
        let textBuf = [];
        const flushText = () => {
            if (textBuf.length) {
                blocks.push({ type: 'text', value: textBuf.join('\n') });
                textBuf = [];
            }
        };
        for (let i = 0; i < lines.length; i++) {
            const line = lines[i];
            const m = line.trim().match(imgLinePattern);
            if (m) {
                flushText();
                const content = [];
                while (coverContent && lines[i + 1]?.startsWith('> ')) {
                    content.push(lines[++i].slice(2));
                }
                blocks.push({ type: 'image', alt: m[1], url: m[2], content: content.join('\n') });
            } else {
                textBuf.push(line);
            }
        }
        flushText();
        return blocks;
    }

    function serializeBlocks(blocks) {
        return blocks.map(block => {
            if (block.type === 'text') return block.value;
            const image = `![${block.alt}](${block.url})`;
            return block.content ? image + '\n> ' + block.content.replaceAll('\n', '\n> ') : image;
        }).join('\n');
    }

    function promoteImage(url, bodyIndex) {
        const blocks = parseBlocks(bodyField.value);
        const index = bodyIndex ?? blocks.findIndex(block => block.type === 'image' && block.url === url);
        const previous = coverField.value.trim();
        const nextCaption = index >= 0 ? blocks[index].alt : previous === url ? coverCaption.value : '';
        const nextContent = index >= 0 ? blocks[index].content : previous === url ? coverContent.value : '';
        if (index >= 0) {
            const previousIsImage = /^(?:https?:\/\/|\/(?!\/))[^\s)]+$/i.test(previous)
                && !/\.(?:pdf|docx)(?:[?#]|$)/i.test(previous);
            if (previousIsImage && previous !== url) {
                blocks[index] = { type: 'image', url: previous, alt: coverCaption.value, content: coverContent.value };
            } else {
                blocks.splice(index, 1);
            }
            bodyField.value = serializeBlocks(blocks);
        }

        const pendingFile = editor.elements.namedItem('imageFile');
        if (pendingFile) pendingFile.value = '';
        coverField.value = url;
        coverField.dispatchEvent(new Event('change', { bubbles: true }));
        coverCaption.value = nextCaption;
        coverContent.value = nextContent;
        coverCaption.dispatchEvent(new Event('input', { bubbles: true }));
        renderReviewBlocks();
    }

    if (coverWrap && coverField && bodyField) chooseReviewCover = promoteImage;

    function renderReviewBlocks(focusImageIndex) {
        if (!reviewBlocksEl || !bodyField) return;
        const blocks = parseBlocks(bodyField.value);
        reviewBlocksEl.innerHTML = '';
        let dropTarget;

        function clearDropTarget() {
            dropTarget?.classList.remove('drop-before', 'drop-after', 'drop-on');
            dropTarget = null;
        }

        function moveImage(from, to, restoreFocus = false) {
            if (from === to) return;
            const [image] = blocks.splice(from, 1);
            blocks.splice(to, 0, image);
            bodyField.value = serializeBlocks(blocks);
            const imageIndex = restoreFocus ? blocks.slice(0, to).filter(b => b.type === 'image').length : undefined;
            renderReviewBlocks(imageIndex);
        }

        function startImageDrag(event, index, card) {
            if (event.button !== 0 || !event.isPrimary) return;
            event.preventDefault();
            const image = event.currentTarget;
            const pointerId = event.pointerId;
            const listeners = new AbortController();
            const { signal } = listeners;
            const startX = event.clientX;
            const startY = event.clientY;
            let x = startX;
            let y = startY;
            let moving = false;
            let frame;
            let destination;
            let thumbnail;
            let lastFrameTime;
            let needsUpdate = false;
            const rows = Array.from(reviewBlocksEl.children);
            const scrollsWithinPanel = getComputedStyle(reviewPanel).overflowY === 'auto';

            image.setPointerCapture(pointerId);

            function updateDropTarget() {
                let next;
                let marker;
                let target;
                const hovered = document.elementFromPoint(x, y);
                const row = hovered?.closest('.review-image-block');
                if (index !== -1 && coverWrap?.contains(hovered)) {
                    next = -1;
                    target = coverWrap;
                    marker = 'drop-on';
                } else if (row?.parentElement === reviewBlocksEl) {
                    next = rows.indexOf(row);
                    target = row;
                    marker = 'drop-on';
                } else if (index !== -1 && reviewPanel.contains(hovered)) {
                    let low = 0;
                    let high = rows.length;
                    while (low < high) {
                        const middle = Math.floor((low + high) / 2);
                        const bounds = rows[middle].getBoundingClientRect();
                        if (y < bounds.top + bounds.height / 2) high = middle;
                        else low = middle + 1;
                    }
                    next = low - Number(index < low);
                    target = rows[low] ?? rows.at(-1);
                    marker = low === rows.length ? 'drop-after' : 'drop-before';
                }
                destination = next;
                if (target === dropTarget && target?.classList.contains(marker)) return;
                clearDropTarget();
                if (next === undefined || next === index) return;
                dropTarget = target;
                dropTarget.classList.add(marker);
            }

            function scrollPreview(delta) {
                if (scrollsWithinPanel && reviewPanel.scrollHeight > reviewPanel.clientHeight) {
                    reviewPanel.scrollTop += delta;
                } else {
                    window.scrollBy({ top: delta, behavior: 'instant' });
                }
            }

            function drawDrag(time) {
                const elapsed = Math.min(time - (lastFrameTime ?? time - 16), 32);
                lastFrameTime = time;
                const bounds = reviewPanel.getBoundingClientRect();
                const top = Math.max(0, bounds.top);
                const bottom = Math.min(window.innerHeight, bounds.bottom);
                const edge = Math.min(72, (bottom - top) / 3);
                if (edge > 0 && x >= bounds.left && x <= bounds.right && y >= top && y <= bottom) {
                    const proximity = y < top + edge ? (y - top - edge) / edge
                        : y > bottom - edge ? (y - bottom + edge) / edge : 0;
                    if (proximity) {
                        scrollPreview(elapsed * proximity);
                        needsUpdate = true;
                    }
                }
                if (needsUpdate) {
                    updateDropTarget();
                    thumbnail.style.transform = `translate3d(${x + 14}px, ${y + 14}px, 0)`;
                    needsUpdate = false;
                }
                frame = requestAnimationFrame(drawDrag);
            }

            image.addEventListener('pointermove', event => {
                if (event.pointerId !== pointerId) return;
                x = event.clientX;
                y = event.clientY;
                if (!moving && Math.hypot(x - startX, y - startY) >= 5) {
                    moving = true;
                    card.classList.add('is-moving');
                    thumbnail = document.createElement('img');
                    thumbnail.className = 'review-drag-thumbnail';
                    thumbnail.src = image.currentSrc || image.src;
                    thumbnail.alt = '';
                    thumbnail.setAttribute('aria-hidden', 'true');
                    thumbnail.style.transform = `translate3d(${x + 14}px, ${y + 14}px, 0)`;
                    document.body.appendChild(thumbnail);
                    frame = requestAnimationFrame(drawDrag);
                }
                needsUpdate = true;
            }, { signal });

            window.addEventListener('wheel', event => {
                if (!moving) return;
                event.preventDefault();
                const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? reviewPanel.clientHeight : 1;
                scrollPreview(event.deltaY * unit);
                needsUpdate = true;
            }, { passive: false, capture: true, signal });

            function finish(event) {
                if (event.pointerId !== pointerId) return;
                if (moving && event.type === 'pointerup') {
                    x = event.clientX;
                    y = event.clientY;
                    updateDropTarget();
                }
                listeners.abort();
                cancelAnimationFrame(frame);
                thumbnail?.remove();
                card.classList.remove('is-moving');
                clearDropTarget();
                if (!moving || event.type !== 'pointerup' || destination === undefined || destination === index) return;
                if (destination === -1) promoteImage(blocks[index].url, index);
                else if (index === -1) promoteImage(blocks[destination].url, destination);
                else moveImage(index, destination);
            }

            image.addEventListener('pointerup', finish, { signal });
            image.addEventListener('pointercancel', finish, { signal });
            image.addEventListener('lostpointercapture', finish, { signal });
        }

        if (coverImage) {
            coverImage.draggable = false;
            coverImage.onpointerdown = event => {
                const url = coverField.value.trim();
                if (url && !coverImage.getAttribute('src')?.startsWith('blob:')) {
                    startImageDrag(event, -1, coverWrap);
                }
            };
        }

        blocks.forEach((block, index) => {
            if (block.type === 'image') {
                const card = document.createElement('div');
                card.className = 'review-image-block';

                const img = document.createElement('img');
                img.src = block.url;
                img.alt = block.alt || 'Ảnh minh họa';
                img.draggable = false;
                img.title = reviewLabel('Kéo ảnh để đổi vị trí');
                img.addEventListener('pointerdown', event => startImageDrag(event, index, card));
                card.appendChild(img);

                const description = document.createElement('p');
                description.className = 'review-cover-caption';
                description.textContent = block.alt;
                description.hidden = !block.alt.trim();
                card.appendChild(description);

                const bar = document.createElement('div');
                bar.className = 'review-image-bar';

                const caption = document.createElement('input');
                caption.type = 'text';
                caption.value = block.alt;
                caption.id = 'review-block-caption-' + index;
                caption.placeholder = reviewLabel('Nhập mô tả ảnh hoặc nguồn ảnh');
                const label = document.createElement('label');
                label.htmlFor = caption.id;
                label.textContent = reviewLabel('Mô tả ảnh / nguồn ảnh');
                caption.addEventListener('input', () => {
                    blocks[index].alt = caption.value.trim();
                    description.textContent = caption.value;
                    description.hidden = !blocks[index].alt;
                    img.alt = blocks[index].alt || 'Ảnh minh họa';
                    bodyField.value = serializeBlocks(blocks);
                });
                bar.append(label, caption);
                if (coverContent) {
                    const content = document.createElement('textarea');
                    content.id = 'review-block-content-' + index;
                    content.rows = 3;
                    content.placeholder = reviewLabel('Nhập nội dung…');
                    content.value = block.content;
                    const contentLabel = document.createElement('label');
                    contentLabel.htmlFor = content.id;
                    contentLabel.textContent = reviewLabel('Nhập nội dung');
                    content.addEventListener('input', () => {
                        block.content = content.value;
                        bodyField.value = serializeBlocks(blocks);
                    });
                    bar.append(contentLabel, content);
                }

                const upBtn = document.createElement('button');
                upBtn.type = 'button';
                upBtn.className = 'button';
                upBtn.textContent = reviewLabel('↑ Lên');
                upBtn.title = reviewLabel('Đưa ảnh lên');
                upBtn.disabled = index === 0;
                upBtn.addEventListener('click', () => moveImage(index, index - 1, true));

                const downBtn = document.createElement('button');
                downBtn.type = 'button';
                downBtn.className = 'button';
                downBtn.textContent = reviewLabel('↓ Xuống');
                downBtn.title = reviewLabel('Đưa ảnh xuống');
                downBtn.disabled = index === blocks.length - 1;
                downBtn.addEventListener('click', () => moveImage(index, index + 1, true));

                const delBtn = document.createElement('button');
                delBtn.type = 'button';
                delBtn.className = 'button action-delete';
                delBtn.textContent = reviewLabel('Gỡ ảnh');
                delBtn.title = reviewLabel('Xóa ảnh khỏi bài');
                delBtn.addEventListener('click', () => {
                    blocks.splice(index, 1);
                    bodyField.value = serializeBlocks(blocks);
                    renderReviewBlocks();
                });

                bar.append(upBtn, downBtn, delBtn);
                card.appendChild(bar);
                reviewBlocksEl.appendChild(card);
            } else {
                const textEl = document.createElement('div');
                textEl.className = 'review-text-block';
                textEl.contentEditable = 'plaintext-only';
                textEl.setAttribute('role', 'textbox');
                textEl.setAttribute('aria-label', reviewLabel('Nội dung'));
                textEl.setAttribute('aria-multiline', 'true');
                textEl.dataset.placeholder = reviewLabel('Nhập nội dung…');
                textEl.textContent = block.value;
                textEl.addEventListener('input', () => {
                    blocks[index].value = textEl.innerText.replace(/\r\n/g, '\n');
                    bodyField.value = serializeBlocks(blocks);
                });
                reviewBlocksEl.appendChild(textEl);
            }
        });
        if (Number.isInteger(focusImageIndex)) {
            reviewBlocksEl.querySelectorAll('.review-image-bar input')[focusImageIndex]?.focus();
        }
    }

    if (bodyField && reviewBlocksEl) {
        bodyField.addEventListener('input', () => {
            if (!reviewBlocksEl.contains(document.activeElement)) {
                renderReviewBlocks();
            }
        });
        renderReviewBlocks();
    }

    const multiBox = document.querySelector('[data-multi-image-editor]');
    if (multiBox && bodyField) {
        const picker = multiBox.querySelector('#multi-image-picker');
        const tray = multiBox.querySelector('[data-multi-image-tray]');
        const feedback = multiBox.querySelector('[data-multi-image-feedback]');
        const token = editor.querySelector('[name="__RequestVerificationToken"]')?.value ?? '';
        const uploadUrl = multiBox.dataset.uploadUrl;
        const coverInput = editor.elements.namedItem('ImageUrl');

        const insertImageAtCursor = (url) => {
            const snippet = `\n![Mô tả ảnh](${url})\n`;
            const start = bodyField.selectionStart ?? bodyField.value.length;
            const end = bodyField.selectionEnd ?? bodyField.value.length;
            bodyField.value = bodyField.value.slice(0, start) + snippet + bodyField.value.slice(end);
            renderReviewBlocks();
        };

        const addTrayTile = (url) => {
            const tile = document.createElement('div');
            tile.className = 'multi-image-tile';
            tile.innerHTML = `<img src="${url}" alt="Ảnh đã tải" />`;
            const removeBtn = document.createElement('button');
            removeBtn.type = 'button';
            removeBtn.className = 'multi-image-remove';
            removeBtn.textContent = '×';
            removeBtn.title = 'Xóa ảnh này';
            removeBtn.addEventListener('click', () => {
                tile.remove();
                const escaped = url.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
                bodyField.value = bodyField.value
                    .replace(new RegExp(`^!\\[.*\\]\\(${escaped}\\)\\r?$`, 'gm'), '')
                    .trim();
                renderReviewBlocks();
            });
            tile.appendChild(removeBtn);
            const actions = document.createElement('div');
            actions.className = 'multi-image-tile-actions';

            const insertBtn = document.createElement('button');
            insertBtn.type = 'button';
            insertBtn.className = 'button';
            insertBtn.textContent = '+ Chèn';
            insertBtn.addEventListener('click', () => insertImageAtCursor(url));
            actions.appendChild(insertBtn);

            if (coverInput) {
                const coverBtn = document.createElement('button');
                coverBtn.type = 'button';
                coverBtn.className = 'button';
                coverBtn.textContent = 'Ảnh bìa';
                coverBtn.addEventListener('click', () => {
                    chooseReviewCover?.(url);
                });
                actions.appendChild(coverBtn);
            }

            tile.appendChild(actions);
            tray.appendChild(tile);
        };

        picker?.addEventListener('change', async () => {
            if (!picker.files?.length) return;
            feedback.hidden = true;
            const fd = new FormData();
            Array.from(picker.files).forEach(f => fd.append('files', f));
            try {
                const res = await fetch(uploadUrl, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token },
                    body: fd
                });
                const data = await res.json();
                if (!res.ok) {
                    feedback.textContent = data.error || 'Không thể tải ảnh lên.';
                    feedback.hidden = false;
                } else {
                    (data.urls || []).forEach(u => {
                        addTrayTile(u);
                        insertImageAtCursor(u);
                    });
                }
            } catch {
                feedback.textContent = 'Lỗi kết nối khi tải ảnh.';
                feedback.hidden = false;
            } finally {
                picker.value = '';
            }
        });
    }

    const wordImport = document.querySelector('[data-word-import]');
    if (wordImport) {
        const wordInput = wordImport.querySelector('#word-import-file');
        const wordFeedback = wordImport.querySelector('[data-word-feedback]');
        const importUrl = wordImport.dataset.importUrl;
        const wBodyField = editor.elements.namedItem(wordImport.dataset.bodyField);
        const wSummaryField = editor.elements.namedItem(wordImport.dataset.summaryField);
        const wTitleField = editor.elements.namedItem('Title');
        const wCoverField = editor.elements.namedItem('ImageUrl');
        const token = editor.querySelector('[name="__RequestVerificationToken"]')?.value ?? '';

        wordInput?.addEventListener('change', async () => {
            const file = wordInput.files?.[0];
            if (!file) return;
            wordFeedback.hidden = true;
            const fd = new FormData();
            fd.append('file', file);
            try {
                const res = await fetch(importUrl, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token },
                    body: fd
                });
                const data = await res.json();
                if (!res.ok) {
                    wordFeedback.textContent = data.error || 'Không thể nhập file Word.';
                    wordFeedback.hidden = false;
                    return;
                }
                if (data.title && wTitleField && !wTitleField.value.trim()) {
                    wTitleField.value = data.title;
                    wTitleField.dispatchEvent(new Event('input', { bubbles: true }));
                }
                if (data.summary && wSummaryField && !wSummaryField.value.trim()) {
                    wSummaryField.value = data.summary;
                    wSummaryField.dispatchEvent(new Event('input', { bubbles: true }));
                }
                if (data.body && wBodyField) {
                    wBodyField.value = data.body;
                    wBodyField.dispatchEvent(new Event('input', { bubbles: true }));
                }
                if (data.coverImageUrl && wCoverField && !wCoverField.value.trim()) {
                    chooseReviewCover?.(data.coverImageUrl);
                }
                wordFeedback.textContent = `Đã nhập nội dung từ "${file.name}" (${(data.imageUrls || []).length} ảnh).`;
                wordFeedback.style.color = 'var(--accent)';
                wordFeedback.hidden = false;
            } catch {
                wordFeedback.textContent = 'Lỗi kết nối khi đọc file Word.';
                wordFeedback.style.color = 'var(--danger)';
                wordFeedback.hidden = false;
            } finally {
                wordInput.value = '';
            }
        });
    }
}

const imageEditor = document.querySelector('[data-image-editor]');
if (imageEditor) {
    const projectForm = imageEditor.closest('form');
    const source = projectForm.querySelector('[name="ImageUrl"]');
    const file = imageEditor.querySelector('[type="file"]');
    const preview = imageEditor.querySelector('[data-image-preview]');
    const tile = imageEditor.querySelector('[data-attachment-tile]');
    const placeholder = imageEditor.querySelector('[data-image-placeholder]');
    const clear = imageEditor.querySelector('[data-image-clear]');
    const feedback = imageEditor.querySelector('[data-image-feedback]');
    const card = imageEditor.querySelector('[data-file-card]');
    const fileType = imageEditor.querySelector('[data-file-type]');
    const fileName = imageEditor.querySelector('[data-file-name]');
    const reviewCoverWrap = document.querySelector('[data-review-cover-wrap]');
    const reviewCoverImg = document.querySelector('[data-review-cover-img]');
    const reviewCoverEmpty = reviewCoverWrap?.querySelector('[data-review-cover-empty]');
    reviewCoverImg?.addEventListener('error', () => {
        reviewCoverImg.hidden = true;
        reviewCoverEmpty.hidden = false;
    });
    let objectUrl;
    let captionSource = source.value.trim();

    function refreshPreview() {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = undefined;

        const selected = file.files[0];
        const invalid = selected && selected.size > 5 * 1024 * 1024;
        const supported = !selected || /\.(jpe?g|png|webp|pdf|docx)$/i.test(selected.name);
        const error = invalid ? 'Tệp không được vượt quá 5 MB.'
            : supported ? '' : 'Chọn tệp JPG, PNG, WebP, PDF hoặc DOCX.';
        file.setCustomValidity(error);
        feedback.textContent = error;
        feedback.hidden = !error;
        clear.hidden = !selected;

        const url = source.value.trim();
        const remote = /^https?:\/\//i.test(url);
        const local = /^\/(?!\/)/.test(url) && !url.includes('\\');
        if (selected && !error) objectUrl = URL.createObjectURL(selected);

        const attachment = (objectUrl ? selected.name : local && url.startsWith('/uploads/projects/') ? url : '')
            .match(/\.(pdf|docx)$/i);
        const mediaSource = objectUrl || ((remote || local) ? url : '');
        const nextSource = attachment ? '' : mediaSource;
        const currentCaptionSource = nextSource ? selected || url : '';
        if (currentCaptionSource !== captionSource) {
            const caption = projectForm.elements.namedItem('ImageCaption');
            if (caption) {
                caption.value = '';
                projectForm.elements.namedItem('ImageContent').value = '';
                caption.dispatchEvent(new Event('input', { bubbles: true }));
            }
            captionSource = currentCaptionSource;
        }
        card.hidden = !attachment;
        if (attachment) {
            card.href = mediaSource;
            const inlinePdf = attachment[1].toLowerCase() === 'pdf';
            if (inlinePdf) {
                card.removeAttribute('download');
                card.target = '_blank';
            } else {
                card.download = objectUrl ? selected.name : '';
                card.removeAttribute('target');
            }
            fileType.textContent = attachment[1].toUpperCase();
            fileName.textContent = objectUrl ? selected.name : inlinePdf ? 'Mở PDF' : 'Tải tệp đã lưu';
        } else {
            card.removeAttribute('href');
        }
        preview.hidden = !nextSource;
        if (tile) tile.hidden = !(nextSource || attachment);
        placeholder.hidden = Boolean(nextSource || attachment);
        placeholder.textContent = 'Thả nhiều ảnh hoặc dán bằng Ctrl + V';
        if (nextSource) preview.src = nextSource;
        else preview.removeAttribute('src');

        if (reviewCoverWrap && reviewCoverImg) {
            reviewCoverImg.hidden = !nextSource;
            reviewCoverEmpty.hidden = Boolean(nextSource);
            if (nextSource) reviewCoverImg.src = nextSource;
            else reviewCoverImg.removeAttribute('src');
        }
    }

    preview.addEventListener('error', () => {
        preview.hidden = true;
        placeholder.hidden = false;
        placeholder.textContent = 'Không thể xem trước ảnh này';
    });

    async function handleSelectedFiles(fileList) {
        const files = Array.from(fileList || []);
        if (!files.length) return;

        const isImageOnly = files.every(f => /\.(jpe?g|png|webp|gif)$/i.test(f.name));
        const uploadUrl = imageEditor.dataset.uploadUrl;
        const targetFieldName = imageEditor.dataset.targetField;
        const targetField = targetFieldName ? projectForm.elements.namedItem(targetFieldName) : null;
        const tray = imageEditor.querySelector('[data-multi-image-tray]');
        const token = projectForm.querySelector('[name="__RequestVerificationToken"]')?.value ?? '';

        if (isImageOnly && uploadUrl && targetField) {
            feedback.hidden = true;
            const fd = new FormData();
            files.forEach(f => fd.append('files', f));
            try {
                const res = await fetch(uploadUrl, {
                    method: 'POST',
                    headers: { 'RequestVerificationToken': token },
                    body: fd
                });
                const data = await res.json();
                if (!res.ok) {
                    feedback.textContent = data.error || 'Không thể tải ảnh lên.';
                    feedback.hidden = false;
                    return;
                }
                const urls = data.urls || [];
                if (urls.length) {
                    const initialCover = source.value.trim() ? null : urls[0];
                    if (initialCover) source.value = initialCover;
                    urls.forEach(u => {
                        if (tray) {
                            const item = document.createElement('div');
                            item.className = 'multi-image-tile';
                            item.innerHTML = `<img src="${u}" alt="Ảnh dự án" />`;
                            const removeBtn = document.createElement('button');
                            removeBtn.type = 'button';
                            removeBtn.className = 'multi-image-remove';
                            removeBtn.textContent = '×';
                            removeBtn.title = 'Xóa ảnh này';
                            removeBtn.addEventListener('click', () => {
                                item.remove();
                                const escaped = u.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
                                targetField.value = targetField.value
                                    .replace(new RegExp(`^!\\[.*\\]\\(${escaped}\\)(?:\\r?\\n> [^\\r\\n]*)*\\r?$`, 'gm'), '')
                                    .trim();
                                if (source.value.trim() === u) {
                                    source.value = '';
                                }
                                targetField.dispatchEvent(new Event('input', { bubbles: true }));
                                refreshPreview();
                            });
                            item.appendChild(removeBtn);
                            const actions = document.createElement('div');
                            actions.className = 'multi-image-tile-actions';
                            const ins = document.createElement('button');
                            ins.type = 'button';
                            ins.className = 'button';
                            ins.textContent = '+ Chèn';
                            ins.addEventListener('click', () => {
                                targetField.value = (targetField.value ? targetField.value + '\n' : '') + `![](${u})`;
                                targetField.dispatchEvent(new Event('input', { bubbles: true }));
                            });
                            const cov = document.createElement('button');
                            cov.type = 'button';
                            cov.className = 'button';
                            cov.textContent = 'Ảnh bìa';
                            cov.addEventListener('click', () => {
                                chooseReviewCover?.(u);
                            });
                            actions.append(ins, cov);
                            item.appendChild(actions);
                            tray.appendChild(item);
                        }
                        if (u !== initialCover) {
                            targetField.value = (targetField.value ? targetField.value + '\n' : '') + `![](${u})`;
                        }
                    });
                    targetField.dispatchEvent(new Event('input', { bubbles: true }));
                    file.value = '';
                    refreshPreview();
                }
            } catch {
                feedback.textContent = 'Lỗi kết nối khi tải ảnh.';
                feedback.hidden = false;
            }
            return;
        }

        if (files.length > 1) {
            feedback.textContent = 'Tài liệu PDF/DOCX chỉ đính kèm 1 tệp mỗi lần.';
            feedback.hidden = false;
            return;
        }
        refreshPreview();
    }

    file.addEventListener('change', () => handleSelectedFiles(file.files));
    source.addEventListener('input', refreshPreview);
    source.addEventListener('change', refreshPreview);
    clear.addEventListener('click', () => {
        file.value = '';
        source.value = '';
        refreshPreview();
        file.focus();
    });
    projectForm.addEventListener('dragover', event => {
        const transfer = event.dataTransfer;
        if (!transfer || (transfer.types.length && !Array.from(transfer.types).includes('Files'))) return;
        event.preventDefault();
        transfer.dropEffect = 'copy';
        imageEditor.classList.add('is-dragging');
    }, true);
    projectForm.addEventListener('dragleave', event => {
        if (!projectForm.contains(event.relatedTarget)) imageEditor.classList.remove('is-dragging');
    });
    function attachFiles(files) {
        const dt = new DataTransfer();
        Array.from(files).forEach(f => dt.items.add(f));
        file.files = dt.files;
        handleSelectedFiles(file.files);
    }

    projectForm.addEventListener('paste', event => {
        const files = event.clipboardData?.files;
        if (!files?.length) return;
        event.preventDefault();
        attachFiles(files);
    });

    projectForm.addEventListener('drop', event => {
        imageEditor.classList.remove('is-dragging');
        const files = event.dataTransfer?.files;
        if (!files?.length && !imageEditor.contains(event.target)) return;
        event.preventDefault();
        if (!files?.length) {
            feedback.textContent = 'Hãy kéo tệp từ File Explorer hoặc bấm Chọn tệp.';
            feedback.hidden = false;
            return;
        }
        attachFiles(files);
    }, true);

    refreshPreview();
}
