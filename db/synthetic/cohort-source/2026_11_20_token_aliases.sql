/*
 * Reason: Keep a durable record that a linked extra student's old token now means the member, so quiz sheet rows still match
 *
 * EXPAND ONLY. Creates the empty table token_aliases. One row per link: old_token is
 * the token of the extra student that was removed, member_token the token of the
 * member that now holds the records. No live code reads or writes it until the link
 * ships (PR 1179), so it is safe against live code. IF NOT EXISTS makes a second run
 * change nothing.
 *
 * VERIFY. Must return the four columns old_token, member_token, linked_by, linked_at:
 *   SELECT column_name FROM information_schema.columns
 *   WHERE table_schema = DATABASE() AND table_name = 'token_aliases' ORDER BY ordinal_position
 *
 * TO UNDO. Roll forward only: a new migration drops the table while it is still unused.
 */

CREATE TABLE IF NOT EXISTS `token_aliases` (
  `old_token` int(11) NOT NULL COMMENT 'users.token of the extra student that was removed',
  `member_token` int(11) NOT NULL COMMENT 'users.token of the member that now holds the records',
  `linked_by` int(11) NOT NULL COMMENT 'users.token of the super admin who made the link',
  `linked_at` datetime NOT NULL DEFAULT current_timestamp(),
  PRIMARY KEY (`old_token`),
  KEY `idx_token_aliases_member` (`member_token`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_520_ci;
