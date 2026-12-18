using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolMS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218101408_AddAttendanceAndSms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "attendance_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                edit_days_back = table.Column<int>(type: "integer", nullable: false),
                weekly_off_days = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                absent_sms = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_attendance_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "holidays",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                from_date = table.Column<DateOnly>(type: "date", nullable: false),
                to_date = table.Column<DateOnly>(type: "date", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_holidays", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "sms_outbox",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                to = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: true),
                dedupe_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                provider_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sms_outbox", x => x.id);
                table.ForeignKey(
                    name: "fk_sms_outbox_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id");
            });

        migrationBuilder.CreateTable(
            name: "sms_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                url_template = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                post_body_template = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                sender_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                international_format = table.Column<bool>(type: "boolean", nullable: false),
                success_marker = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                max_attempts = table.Column<int>(type: "integer", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sms_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "sms_templates",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sms_templates", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "student_attendance",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                section_id = table.Column<Guid>(type: "uuid", nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                remarks = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_student_attendance", x => x.id);
                table.ForeignKey(
                    name: "fk_student_attendance_academic_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "academic_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_student_attendance_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_student_attendance_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_attendance_settings_school_id",
            table: "attendance_settings",
            column: "school_id",
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_holidays_from_date",
            table: "holidays",
            column: "from_date");

        migrationBuilder.CreateIndex(
            name: "ix_holidays_school_id",
            table: "holidays",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_sms_outbox_created_at",
            table: "sms_outbox",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ix_sms_outbox_school_id",
            table: "sms_outbox",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_sms_outbox_school_id_dedupe_key",
            table: "sms_outbox",
            columns: new[] { "school_id", "dedupe_key" },
            unique: true,
            filter: "is_deleted = false AND dedupe_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_sms_outbox_status_next_attempt_at",
            table: "sms_outbox",
            columns: new[] { "status", "next_attempt_at" });

        migrationBuilder.CreateIndex(
            name: "ix_sms_outbox_student_id",
            table: "sms_outbox",
            column: "student_id");

        migrationBuilder.CreateIndex(
            name: "ix_sms_settings_school_id",
            table: "sms_settings",
            column: "school_id",
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_sms_templates_school_id",
            table: "sms_templates",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_sms_templates_school_id_name",
            table: "sms_templates",
            columns: new[] { "school_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_student_attendance_date",
            table: "student_attendance",
            column: "date");

        migrationBuilder.CreateIndex(
            name: "ix_student_attendance_school_id",
            table: "student_attendance",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_attendance_section_id_date",
            table: "student_attendance",
            columns: new[] { "section_id", "date" });

        migrationBuilder.CreateIndex(
            name: "ix_student_attendance_session_id",
            table: "student_attendance",
            column: "session_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_attendance_student_id_date",
            table: "student_attendance",
            columns: new[] { "student_id", "date" },
            unique: true,
            filter: "is_deleted = false");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "attendance_settings");

        migrationBuilder.DropTable(
            name: "holidays");

        migrationBuilder.DropTable(
            name: "sms_outbox");

        migrationBuilder.DropTable(
            name: "sms_settings");

        migrationBuilder.DropTable(
            name: "sms_templates");

        migrationBuilder.DropTable(
            name: "student_attendance");
    }
}
