// Shared phone/email rules so every form reports the same PH (+63) exceptions
// and normalizes numbers to the 11-digit local form the API stores.
(function () {
    const EMAIL_RE = /^[A-Za-z0-9._%+\-]+@[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?)+$/;

    function normalizePhone(value) {
        if (!value) return '';
        const raw = String(value).trim();
        if (raw.length > 24) return '';
        let digits = raw.replace(/\D/g, '');
        if (!digits) return '';
        if (digits.startsWith('0063')) digits = digits.slice(2);
        if (digits.startsWith('63') && digits.length === 12) digits = digits.slice(2);
        else if (digits.startsWith('630') && digits.length === 13) digits = digits.slice(2);
        if (digits.length === 10 && digits.charAt(0) === '9') digits = '0' + digits;
        return (digits.length === 11 && digits.startsWith('09')) ? digits : '';
    }

    function isEmail(value) {
        const v = String(value || '').trim();
        return v.length > 0 && v.length <= 150 && EMAIL_RE.test(v);
    }

    function normalizeContact(value) {
        const v = String(value || '').trim();
        if (!v) return '';
        if (v.indexOf('@') >= 0) return isEmail(v) ? v : '';
        return normalizePhone(v);
    }

    window.AmrContact = {
        normalizePhone: normalizePhone,
        isEmail: isEmail,
        normalizeContact: normalizeContact,
        phoneException: 'Phone Exception: enter a valid PH mobile number (09XXXXXXXXX, +63 9XXXXXXXXX, or 9XXXXXXXXX).',
        emailException: 'Email Exception: enter a valid email address (e.g., you@example.com).',
        contactException: 'Contact Exception: enter a valid email address or PH mobile number (09XXXXXXXXX or +63 9XXXXXXXXX).'
    };
})();
