'use strict';

// A same-language profile, its user's language and call's language the same, only re-voices and translates nothing
// (G17). The page's one place for telling one apart: Profiles' rows, the header chip and its menu, and the editor ask
// here of a profile, and the transcript asks here of an entry, whose two language marks are the profile's.

// The short mark a same-language profile carries in place of a language pair.
const sameLanguageMark = 'voice only';

// The mark Incoming carries under a same-language profile: what the call says is shown, never voiced (G13).
const sameLanguageIncomingMark = 'shown only';

// What the profile editor says once both languages are the same, in the context hint's place and on its one line:
// nothing is translated, so the context is not used, and incoming is only shown, never voiced (G13).
const sameLanguageEditorWords = 'It only re-voices: Incoming is shown, not voiced.';

function isSameLanguageProfile(profile) {
  return Boolean(profile && profile.userLanguage) && profile.userLanguage === profile.callLanguage;
}

// An entry sent with no marks is not one.
function isSameLanguageEntry(entry) {
  return Boolean(entry.recognizedLanguage) && entry.recognizedLanguage === entry.translatedLanguage;
}

// The profile's languages as a pair, or under a same-language profile its one language and the mark.
function sameLanguagePair(profile, from, to, separator, name) {
  return isSameLanguageProfile(profile) ? name(from) + ' · ' + sameLanguageMark : name(from) + separator + name(to);
}

// The language pair of the direction a profile would govern: Outgoing from the user's language, Incoming from the call's.
function profileDirectionPair(profile, direction, separator, name) {
  return direction === 'incoming'
    ? sameLanguagePair(profile, profile.callLanguage, profile.userLanguage, separator, name)
    : sameLanguagePair(profile, profile.userLanguage, profile.callLanguage, separator, name);
}
