// "Görevlerim" Kanban panosu: kartı sürükleyip başka sütuna bırakınca durumu kaydeder.
(function () {
    const columns = document.querySelectorAll('.kanban-column');
    if (columns.length === 0) return;   // Kanban sayfası değilse hiçbir şey yapma

    // ---------- Ayarlar (My.cshtml'deki gizli kutudan) ----------
    const config = document.getElementById('kanban-config');
    const changeUrl = config.dataset.changeUrl;                                         // /Tasks/ChangeStatus
    const token = config.querySelector('input[name="__RequestVerificationToken"]').value; // anti-forgery token
    const errorBox = document.getElementById('kanban-error');

    function showError(message) {
        errorBox.textContent = message;
        errorBox.classList.remove('d-none');
    }

    function hideError() {
        errorBox.classList.add('d-none');
    }

    // (3c) Her sütundaki kartları say: başlıktaki sayıyı ve "Görev yok" yazısını güncelle
    function refreshColumns() {
        columns.forEach(col => {
            const count = col.querySelectorAll('.kanban-card').length;
            col.closest('.kanban-column-wrap').querySelector('.kanban-count').textContent = count;
            col.querySelector('.kanban-empty').classList.toggle('d-none', count > 0);
        });
    }

    let dragged = null;   // o an sürüklenen kart

    // ---------- Kart: sürükleme başlayınca / bitince ----------
    document.querySelectorAll('.kanban-card').forEach(card => {
        card.addEventListener('dragstart', e => {
            dragged = card;
            card.classList.add('dragging');                        // yarı saydam görünsün
            e.dataTransfer.effectAllowed = 'move';
            e.dataTransfer.setData('text/plain', card.dataset.id);  // Firefox'ta sürükleme bu olmadan başlamaz
        });

        card.addEventListener('dragend', () => {
            card.classList.remove('dragging');
            columns.forEach(c => c.classList.remove('drag-over'));  // vurguları temizle
            dragged = null;
        });
    });

    // ---------- Sütun: üzerine gelince / çıkınca / bırakınca ----------
    columns.forEach(col => {
        col.addEventListener('dragover', e => {
            if (!dragged) return;          // dışarıdan sürüklenen şeyleri yok say
            e.preventDefault();            // "buraya bırakılabilir" (varsayılan: bırakılamaz)
            col.classList.add('drag-over');
        });

        col.addEventListener('dragleave', e => {
            // Vurguyu sadece gerçekten sütunun DIŞINA çıkınca kaldır
            if (!col.contains(e.relatedTarget)) col.classList.remove('drag-over');
        });

        // async: içinde sunucunun cevabını "await" ile bekleyeceğiz
        col.addEventListener('drop', async e => {
            e.preventDefault();
            col.classList.remove('drag-over');
            if (!dragged) return;

            // Kartı bir değişkende tut: beklerken dragend çalışıp "dragged"ı null yapar
            const card = dragged;
            const from = card.closest('.kanban-column');

            // Aynı sütuna bırakıldıysa bir şey yapma
            if (from === col) return;

            // Hata olursa geri alabilmek için eski yerini ve eski durumunu hatırla
            const oldNext = card.nextElementSibling;
            const oldStatus = card.dataset.status;   // (3c)

            // 1) Kullanıcı beklemesin: kartı HEMEN yeni sütuna taşı, kaydedilene kadar soluk göster
            col.insertBefore(card, col.querySelector('.kanban-empty'));
            card.dataset.status = col.dataset.status;   // (3c) CSS "✓ Tamamlandı"yı ve menüyü buna göre değiştirir
            refreshColumns();                           // (3c) sayılar + "Görev yok"
            card.classList.add('saving');

            // 2) Sunucuya gönderilecek bilgiler (normal form gönderir gibi)
            const body = new FormData();
            body.append('assignmentId', card.dataset.id);          // hangi atama
            body.append('status', col.dataset.status);             // yeni durum: 0 / 1 / 2
            body.append('__RequestVerificationToken', token);      // anti-forgery token

            try {
                const res = await fetch(changeUrl, {
                    method: 'POST',
                    body: body,
                    // Bu başlık sayesinde sunucu yönlendirme yerine JSON döner
                    headers: { 'X-Requested-With': 'XMLHttpRequest' }
                });

                if (res.status === 403)
                    throw new Error('Bu görevin durumunu değiştirme yetkin yok.');
                if (!res.ok)
                    throw new Error(`Durum kaydedilemedi (hata ${res.status}).`);

                // Oturum kapandıysa sunucu giriş sayfasına yönlendirir: cevap JSON olmaz, burada hata verir
                const data = await res.json().catch(() => null);
                if (!data || !data.ok)
                    throw new Error('Oturumun kapanmış olabilir. Sayfayı yenileyip tekrar dene.');

                hideError();   // başarılı: varsa eski hata mesajını kaldır
            } catch (err) {
                // 3) Hata: kartı eski yerine ve eski durumuna geri koy, mesaj göster
                from.insertBefore(card, oldNext);
                card.dataset.status = oldStatus;   // (3c)
                refreshColumns();                  // (3c)
                // fetch hiç ulaşamadıysa (sunucu kapalı, internet yok) err.message "Failed to fetch" olur
                showError(err.message === 'Failed to fetch'
                    ? 'Sunucuya ulaşılamadı. Bağlantını kontrol edip tekrar dene.'
                    : err.message);
            } finally {
                card.classList.remove('saving');   // başarılı da olsa hatalı da olsa soluk görünüm biter
            }
        });
    });
})();