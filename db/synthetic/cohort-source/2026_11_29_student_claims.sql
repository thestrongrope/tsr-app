/*
 * Reason: Let a class admin share a claim link so an extra student's history moves to the member it belongs to
 *
 * EXPAND ONLY. Creates the empty table student_claims. One row per claim link: extra_token is
 * the extra student, created_by the users.id of the class admin who shared it, status is valid,
 * used, cancelled or waiting (a super admin must finish it), claimed_by_token the member who
 * accepted or was sent to a super admin. A valid link past expires_at is expired, which is
 * never stored. No live code reads or writes it until the release carrying 1136 is live, so it
 * is safe against live code. IF NOT EXISTS makes a second run change nothing.
 *
 * VERIFY. Must return the nine columns id, code, extra_token, created_by, status, expires_at,
 * claimed_by_token, created_at, updated_at:
 *   SELECT column_name FROM information_schema.columns
 *   WHERE table_schema = DATABASE() AND table_name = 'student_claims' ORDER BY ordinal_position
 *
 * TO UNDO. Roll forward only: a new migration drops the table while it is still unused.
 */

CREATE TABLE IF NOT EXISTS `student_claims` (
  `id` int(11) NOT NULL AUTO_INCREMENT,
  `code` varchar(32) NOT NULL COMMENT 'random secret in the claim link',
  `extra_token` int(11) NOT NULL COMMENT 'users.token of the extra student being claimed',
  `created_by` int(11) NOT NULL COMMENT 'users.id of the class admin who shared the link',
  `status` enum('valid','used','cancelled','waiting') NOT NULL DEFAULT 'valid',
  `expires_at` datetime NOT NULL,
  `claimed_by_token` int(11) DEFAULT NULL COMMENT 'users.token of the member who accepted, or who waits for a super admin',
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  `updated_at` datetime NOT NULL DEFAULT current_timestamp() ON UPDATE current_timestamp(),
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_student_claims_code` (`code`),
  KEY `idx_student_claims_extra` (`extra_token`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_520_ci;
