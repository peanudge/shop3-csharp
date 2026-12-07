;;; 6장의 세 problem을 모두 푼다. 06-ordering.lisp 다음에 load한다.
(in-package :shop-user)
(dolist (p '(ch06-ordered ch06-unordered ch06-immediate))
  (format t "~%### ~a~%" p)
  (format t "~s~%" (first (find-plans p :verbose 0))))
