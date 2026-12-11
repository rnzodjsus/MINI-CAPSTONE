// Shared phone/email rules so every form reports the same PH (+63) exceptions
// and normalizes numbers to the 11-digit local form the API stores.
(function () {
    const EMAIL_RE = /^[A-Za-z0-9._%+\-]+@[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?)+$/;
    const EMAIL_EXCEPTION = 'Email Exception: enter a valid email address (e.g., you@example.com). Gmail dots (juan.dela@gmail.com) and +tags (juan+amr@gmail.com) are accepted.';
    const GMAIL_TYPO_DOMAINS = ['gmial.com', 'gmal.com', 'gmai.com', 'gmaill.com', 'gnail.com', 'gmail.con', 'gmail.co', 'gmail.cm', 'gmail.om', 'gmailcom'];

    function gmailTypoDomain(value) {
        const v = String(value || '').trim();
        const at = v.lastIndexOf('@');
        if (at < 0 || at === v.length - 1) return '';
        const domain = v.slice(at + 1).trim().replace(/\.+$/, '').toLowerCase();
        return GMAIL_TYPO_DOMAINS.indexOf(domain) >= 0 ? domain : '';
    }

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
        return v.length > 0 && v.length <= 150 && EMAIL_RE.test(v) && !gmailTypoDomain(v);
    }

    function emailExceptionFor(value) {
        const domain = gmailTypoDomain(value);
        return domain
            ? "Email Exception: '" + domain + "' looks like a misspelled Gmail address. Use @gmail.com — Gmail dots and +tags are accepted."
            : EMAIL_EXCEPTION;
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
        emailExceptionFor: emailExceptionFor,
        phoneException: 'Phone Exception: enter a valid PH mobile number (09XXXXXXXXX, +63 9XXXXXXXXX, or 9XXXXXXXXX).',
        emailException: EMAIL_EXCEPTION,
        contactException: 'Contact Exception: enter a valid email address or PH mobile number (09XXXXXXXXX or +63 9XXXXXXXXX).'
    };
})();
