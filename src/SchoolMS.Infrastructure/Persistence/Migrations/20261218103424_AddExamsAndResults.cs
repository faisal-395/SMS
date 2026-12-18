using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolMS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218103424_AddExamsAndResults : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "exam_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                pass_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 12, scale: 2, nullable: false),
                fail_if_any_subject_fails = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_exam_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "exam_terms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                weightage = table.Column<decimal>(type: "numeric(5,2)", precision: 12, scale: 2, nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                start_date = table.Column<DateOnly>(type: "date", nullable: true),
                end_date = table.Column<DateOnly>(type: "date", nullable: true),
                is_published = table.Column<bool>(type: "boolean", nullable: false),
                published_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                published_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_exam_terms", x => x.id);
                table.ForeignKey(
                    name: "fk_exam_terms_academic_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "academic_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "grade_scale",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                grade = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                min_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 12, scale: 2, nullable: false),
                remarks = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_grade_scale", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "exam_papers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                term_id = table.Column<Guid>(type: "uuid", nullable: false),
                class_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                total_marks = table.Column<decimal>(type: "numeric(6,2)", precision: 12, scale: 2, nullable: false),
                passing_marks = table.Column<decimal>(type: "numeric(6,2)", precision: 12, scale: 2, nullable: false),
                date = table.Column<DateOnly>(type: "date", nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_exam_papers", x => x.id);
                table.ForeignKey(
                    name: "fk_exam_papers_classes_class_id",
                    column: x => x.class_id,
                    principalTable: "classes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_exam_papers_exam_terms_term_id",
                    column: x => x.term_id,
                    principalTable: "exam_terms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_exam_papers_subjects_subject_id",
                    column: x => x.subject_id,
                    principalTable: "subjects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "result_remarks",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                term_id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                remarks = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_result_remarks", x => x.id);
                table.ForeignKey(
                    name: "fk_result_remarks_exam_terms_term_id",
                    column: x => x.term_id,
                    principalTable: "exam_terms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_result_remarks_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "marks",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                paper_id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                obtained = table.Column<decimal>(type: "numeric(6,2)", precision: 12, scale: 2, nullable: true),
                is_absent = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_marks", x => x.id);
                table.ForeignKey(
                    name: "fk_marks_exam_papers_paper_id",
                    column: x => x.paper_id,
                    principalTable: "exam_papers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_marks_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_exam_papers_class_id",
            table: "exam_papers",
            column: "class_id");

        migrationBuilder.CreateIndex(
            name: "ix_exam_papers_school_id",
            table: "exam_papers",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_exam_papers_subject_id",
            table: "exam_papers",
            column: "subject_id");

        migrationBuilder.CreateIndex(
            name: "ix_exam_papers_term_id_class_id_subject_id",
            table: "exam_papers",
            columns: new[] { "term_id", "class_id", "subject_id" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_exam_settings_school_id",
            table: "exam_settings",
            column: "school_id",
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_exam_terms_school_id",
            table: "exam_terms",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_exam_terms_session_id_name",
            table: "exam_terms",
            columns: new[] { "session_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_grade_scale_school_id",
            table: "grade_scale",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_marks_paper_id_student_id",
            table: "marks",
            columns: new[] { "paper_id", "student_id" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_marks_school_id",
            table: "marks",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_marks_student_id",
            table: "marks",
            column: "student_id");

        migrationBuilder.CreateIndex(
            name: "ix_result_remarks_school_id",
            table: "result_remarks",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_result_remarks_student_id",
            table: "result_remarks",
            column: "student_id");

        migrationBuilder.CreateIndex(
            name: "ix_result_remarks_term_id_student_id",
            table: "result_remarks",
            columns: new[] { "term_id", "student_id" },
            unique: true,
            filter: "is_deleted = false");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "exam_settings");

        migrationBuilder.DropTable(
            name: "grade_scale");

        migrationBuilder.DropTable(
            name: "marks");

        migrationBuilder.DropTable(
            name: "result_remarks");

        migrationBuilder.DropTable(
            name: "exam_papers");

        migrationBuilder.DropTable(
            name: "exam_terms");
    }
}
